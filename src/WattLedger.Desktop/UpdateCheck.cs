using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace WattLedger.Desktop;

internal enum UpdateState
{
    Idle, Checking, Current, Available, Failed, Unsupported, Downloading, DownloadFailed,
    VerificationFailed, Installing, InstallFailed, InstallationChanged, Restart, Exiting
}

internal sealed class UpdateCheck : IDisposable
{
    private readonly HttpClient? _client;
    internal UpdateCheck(HttpClient? client = null, UpdateTarget? target = null)
    {
        _client = client;
        _target = target ?? UpdateTarget.Detect();
        _installation = _target?.Snapshot();
    }

    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(30),
        MaxResponseContentBufferSize = 1024 * 1024
    };
    internal static readonly Version Current = new(typeof(UpdateCheck).Assembly.GetName().Version!.ToString(3));
    private readonly UpdateTarget? _target;
    private readonly UpdateTarget.Installation? _installation;
    private readonly CancellationTokenSource _shutdown = new();
    private CancellationTokenSource? _download;
    private Task _transfer = Task.CompletedTask;
    private UpdatePackage? _package;
    private int _percent;
    public UpdateState State { get; private set; }
    public bool CanActivate => State is not (UpdateState.Checking or UpdateState.Installing or UpdateState.Exiting or UpdateState.InstallationChanged);
    public event Action? Changed;
    public event Action? ExitRequested;

    public string Caption => AppText.Get(State switch
    {
        UpdateState.InstallationChanged => "Reopen the app",
        UpdateState.Checking => "Checking…",
        UpdateState.Available => "Download and install",
        UpdateState.Downloading => "Cancel",
        UpdateState.Installing or UpdateState.Exiting => "Installing…",
        UpdateState.Restart => "Restart now",
        UpdateState.DownloadFailed or UpdateState.InstallFailed => "Retry update",
        UpdateState.Failed or UpdateState.VerificationFailed => "Try again",
        _ => "Check for updates"
    });

    public string Label
    {
        get
        {
            var status = State switch
            {
                UpdateState.InstallationChanged => AppText.Get("Installation changed. Quit and reopen WattLedger."),
                UpdateState.Current => AppText.Get("Up to date"),
                UpdateState.Available => AppText.Format("Version {0} available", _package!.Version),
                UpdateState.Failed => AppText.Get("Couldn’t check for updates"),
                UpdateState.Unsupported => AppText.Get("Install updates from a packaged build"),
                UpdateState.Downloading => AppText.Format("Downloading {0} · {1}%", _package!.Version, _percent),
                UpdateState.DownloadFailed => AppText.Get("Download failed"),
                UpdateState.VerificationFailed => AppText.Get("Update verification failed"),
                UpdateState.InstallFailed => AppText.Get("Installation didn’t finish"),
                UpdateState.Restart => AppText.Format("Version {0} installed", _package!.Version),
                _ => ""
            };
            return $"WattLedger {Current}" + (status.Length == 0 ? "" : $"  ·  {status}");
        }
    }

    private void SetState(UpdateState state)
    {
        if (_shutdown.IsCancellationRequested) return;
        State = state;
        Changed?.Invoke();
    }

    public async Task ActivateAsync()
    {
        if (!CanActivate || _shutdown.IsCancellationRequested) return;
        switch (State)
        {
            case UpdateState.Downloading:
                _download?.Cancel();
                return;
            case UpdateState.Available:
            case UpdateState.DownloadFailed:
            case UpdateState.InstallFailed:
                _transfer = UpdateAsync();
                await _transfer;
                return;
            case UpdateState.Restart:
                UpdateTarget.RestartOnExit = _target!.Executable;
                SetState(UpdateState.Exiting);
                ExitRequested?.Invoke();
                return;
        }

        await CheckAsync();
    }

    // A startup check must never execute the button's download, cancel or restart action.
    internal Task CheckOnStartupAsync(bool enabled) =>
        enabled && _target is not null && State == UpdateState.Idle && !_shutdown.IsCancellationRequested
            ? CheckAsync() : Task.CompletedTask;

    private async Task CheckAsync()
    {
        if (_target is not null && !_target.IsUnchanged(_installation))
        {
            SetState(UpdateState.InstallationChanged);
            return;
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        _package = null;
        SetState(UpdateState.Checking);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{UpdatePackage.Repository}/releases/latest");
            request.Headers.UserAgent.ParseAdd($"WattLedger/{Current}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await (_client ?? Http).SendAsync(request, token);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
            var release = json.RootElement;
            var tag = release.GetProperty("tag_name").GetString();
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() ||
                tag is not ['v', ..] || !Version.TryParse(tag.AsSpan(1), out var version) ||
                version.Build < 0 || tag != $"v{version.ToString(3)}")
                throw new JsonException();
            if (_target is not null && !_target.IsUnchanged(_installation)) SetState(UpdateState.InstallationChanged);
            else if (version <= Current) SetState(UpdateState.Current);
            else if (_target is null) SetState(UpdateState.Unsupported);
            else
            {
                _package = UpdatePackage.FromRelease(release, version, _target.Name);
                SetState(UpdateState.Available);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or InvalidOperationException or KeyNotFoundException)
        {
            SetState(UpdateState.Failed);
        }
    }

    private async Task UpdateAsync()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        _download = cancel;
        _percent = 0;
        SetState(UpdateState.Downloading);
        IProgress<int> progress = new Progress<int>(value =>
        {
            if (_download != cancel || State != UpdateState.Downloading || cancel.IsCancellationRequested) return;
            _percent = value;
            Changed?.Invoke();
        });
        DirectoryInfo? staging = null;
        try
        {
            if (!_target!.IsUnchanged(_installation))
            {
                SetState(UpdateState.InstallationChanged);
                return;
            }
            staging = Directory.CreateTempSubdirectory("wattledger-update-");
            var file = Path.Combine(staging.FullName, _package!.Name);
            await using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                await _package.DownloadAsync(_client ?? Http, output, progress.Report, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            SetState(UpdateState.Installing);
            var exit = await _target.InstallAsync(file, _installation);
            if (exit)
            {
                SetState(UpdateState.Exiting);
                ExitRequested?.Invoke();
            }
            else SetState(UpdateState.Restart);
        }
        catch (OperationCanceledException)
        {
            SetState(cancel.IsCancellationRequested ? UpdateState.Available : UpdateState.DownloadFailed);
        }
        catch (UpdateTarget.ChangedException)
        {
            SetState(UpdateState.InstallationChanged);
        }
        catch (InvalidDataException)
        {
            SetState(UpdateState.VerificationFailed);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException
            or Win32Exception or InvalidOperationException or NotSupportedException)
        {
            SetState(State == UpdateState.Installing ? UpdateState.InstallFailed : UpdateState.DownloadFailed);
        }
        finally
        {
            _download = null;
            try { staging?.Delete(recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // Cancel a download, but let an installer that is already changing files finish.
    public Task StopAsync()
    {
        if (!_shutdown.IsCancellationRequested) _shutdown.Cancel();
        return _transfer;
    }

    public void Dispose()
    {
        if (!_shutdown.IsCancellationRequested) _shutdown.Cancel();
        _shutdown.Dispose();
    }
}
