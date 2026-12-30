using Tmds.DBus.Protocol;

namespace WattLedger.Linux;

/// <summary>Watches the session bus for the StatusNotifier host for this window's lifetime.</summary>
internal sealed class TrayHostDetector : IAsyncDisposable
{
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private DBusConnection? _connection;
    private IDisposable? _subscription;
    private IDisposable? _hostSubscription;
    private readonly object _stateLock = new();
    private int _revision;
    private bool _disposed;
    private int _availabilityState = -1;

    public event EventHandler<bool>? AvailabilityChanged;
    public bool? IsAvailable => Volatile.Read(ref _availabilityState) switch
    {
        0 => false,
        1 => true,
        _ => null
    };

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TrayHostDetector));
            if (_connection is not null) return;
            if (string.IsNullOrWhiteSpace(DBusAddress.Session))
            {
                SetAvailability(false);
                return;
            }

            var connection = new DBusConnection(DBusAddress.Session);
            _connection = connection;
            await connection.ConnectAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
            var rule = new MatchRule
            {
                Type = MessageType.Signal,
                Sender = "org.freedesktop.DBus",
                Interface = "org.freedesktop.DBus",
                Member = "NameOwnerChanged",
                Path = "/org/freedesktop/DBus",
                Arg0 = TrayHostState.WatcherName
            };
            _subscription = await connection.AddMatchAsync<string[]>(
                rule,
                static (message, _) =>
                {
                    var reader = message.GetBodyReader();
                    return [reader.ReadString(), reader.ReadString(), reader.ReadString()];
                },
                notification =>
                {
                    if (!notification.HasValue)
                    {
                        NotifyConnectionLost();
                        return;
                    }

                    var values = notification.Value;
                    if (values.Length == 3 && TrayHostState.ApplyOwnerChanged(values[0], values[2]) is { } available)
                    {
                        if (!available) SetAvailability(false);
                        else _ = CheckHostAsync(connection, CancellationToken.None);
                    }
                },
                flags: ObserverFlags.None,
                emitOnCapturedContext: false).AsTask().WaitAsync(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);

            // A watcher can outlive the actual panel. Only hide when it confirms
            // that a StatusNotifierHost is registered to display the icon.
            _hostSubscription = await connection.AddMatchAsync<bool>(
                new MatchRule
                {
                    Type = MessageType.Signal,
                    Sender = TrayHostState.WatcherName,
                    Interface = TrayHostState.WatcherName,
                    Path = "/StatusNotifierWatcher"
                },
                static (message, _) => message.MemberAsString is
                    "StatusNotifierHostRegistered" or "StatusNotifierHostUnregistered",
                notification =>
                {
                    if (!notification.HasValue) NotifyConnectionLost();
                    else if (notification.Value) _ = CheckHostAsync(connection, CancellationToken.None);
                },
                flags: ObserverFlags.None,
                emitOnCapturedContext: false).AsTask().WaitAsync(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);

            await CheckHostAsync(connection, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            ReleaseConnection();
            throw;
        }
        finally { _lifecycle.Release(); }
    }

    private async Task CheckHostAsync(DBusConnection connection, CancellationToken cancellationToken)
    {
        int revision;
        lock (_stateLock) revision = ++_revision;
        bool available;
        try
        {
            available = await HasWatcherAsync(connection, cancellationToken).ConfigureAwait(false)
                && await HasHostAsync(connection, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Missing properties, a bus timeout, or a disappearing panel must
            // never strand the user in a hidden window.
            available = false;
        }
        lock (_stateLock)
        {
            if (revision == _revision && ReferenceEquals(_connection, connection))
            {
                SetAvailability(available);
            }
        }
    }

    internal void SetAvailability(bool available)
    {
        lock (_stateLock)
        {
            _revision++;
            var next = available ? 1 : 0;
            if (Interlocked.Exchange(ref _availabilityState, next) != next)
                AvailabilityChanged?.Invoke(this, available);
        }
    }

    internal void NotifyConnectionLost() => SetAvailability(TrayHostState.ConnectionLost());

    private static async Task<bool> HasHostAsync(DBusConnection connection, CancellationToken cancellationToken)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(
                destination: TrayHostState.WatcherName,
                path: "/StatusNotifierWatcher",
                @interface: "org.freedesktop.DBus.Properties",
                signature: "ss",
                member: "Get");
            writer.WriteString(TrayHostState.WatcherName);
            writer.WriteString("IsStatusNotifierHostRegistered");
            message = writer.CreateMessage();
        }

        return await connection.CallMethodAsync(message,
            static (reply, _) =>
            {
                var reader = reply.GetBodyReader();
                reader.ReadSignature("b");
                return reader.ReadBool();
            })
            .WaitAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> HasWatcherAsync(DBusConnection connection, CancellationToken cancellationToken)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(
                destination: "org.freedesktop.DBus",
                path: "/org/freedesktop/DBus",
                @interface: "org.freedesktop.DBus",
                signature: "s",
                member: "NameHasOwner");
            writer.WriteString(TrayHostState.WatcherName);
            message = writer.CreateMessage();
        }

        return await connection.CallMethodAsync(message,
                static (reply, _) => reply.GetBodyReader().ReadBool())
            .WaitAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
    }

    private void ReleaseConnection()
    {
        var connection = _connection;
        lock (_stateLock)
        {
            _connection = null;
            _revision++;
        }
        _hostSubscription?.Dispose();
        _subscription?.Dispose();
        connection?.Dispose();
        _hostSubscription = null;
        _subscription = null;
        SetAvailability(false);
    }

    public async ValueTask DisposeAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            _disposed = true;
            ReleaseConnection();
        }
        finally { _lifecycle.Release(); }
    }
}
