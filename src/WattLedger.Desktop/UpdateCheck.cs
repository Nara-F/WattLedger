using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;

namespace WattLedger.Desktop;

internal enum UpdateState { Idle, Checking, Current, Available, Failed, BrowserFailed }

internal sealed class UpdateCheck(HttpClient? client = null) : IDisposable
{
    private const string Repository = "Nara-F/WattLedger";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 1024 * 1024
    };
    internal static readonly Version Current = new(typeof(UpdateCheck).Assembly.GetName().Version!.ToString(3));
    private readonly CancellationTokenSource _shutdown = new();
    private Version? _latest;
    public UpdateState State { get; private set; }
    public event Action? Changed;

    public string Caption => AppText.Get(State switch
    {
        UpdateState.Checking => "Checking…",
        UpdateState.Available or UpdateState.BrowserFailed => "View release",
        UpdateState.Failed => "Try again",
        _ => "Check for updates"
    });

    public string Label
    {
        get
        {
            var status = State switch
            {
                UpdateState.Current => AppText.Get("Up to date"),
                UpdateState.Available => AppText.Format("Version {0} available", _latest!),
                UpdateState.Failed => AppText.Get("Couldn’t check for updates"),
                UpdateState.BrowserFailed => AppText.Get("Couldn’t open the browser"),
                _ => ""
            };
            return $"WattLedger {Current}" + (status.Length == 0 ? "" : $"  ·  {status}");
        }
    }

    private void SetState(UpdateState state)
    {
        State = state;
        Changed?.Invoke();
    }

    public async Task ActivateAsync()
    {
        if (State == UpdateState.Checking || _shutdown.IsCancellationRequested) return;
        if (State is UpdateState.Available or UpdateState.BrowserFailed)
        {
            try
            {
                // Only open our own release page, never an arbitrary URL supplied in the response.
                using var browser = Process.Start(new ProcessStartInfo(ReleaseUrl!) { UseShellExecute = true });
                SetState(UpdateState.Available);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                SetState(UpdateState.BrowserFailed);
            }
            return;
        }

        var token = _shutdown.Token;
        SetState(UpdateState.Checking);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
            request.Headers.UserAgent.ParseAdd($"WattLedger/{Current}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await (client ?? Http).SendAsync(request, token);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
            var release = json.RootElement;
            var tag = release.GetProperty("tag_name").GetString();
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() ||
                tag is not ['v', ..] || !Version.TryParse(tag.AsSpan(1), out var version) ||
                version.Build < 0 || tag != $"v{version.ToString(3)}")
                throw new JsonException();
            if (token.IsCancellationRequested) return;
            _latest = version;
            SetState(version > Current ? UpdateState.Available : UpdateState.Current);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or InvalidOperationException or KeyNotFoundException)
        {
            if (!token.IsCancellationRequested) SetState(UpdateState.Failed);
        }
    }

    internal string? ReleaseUrl => _latest > Current ? $"https://github.com/{Repository}/releases/tag/v{_latest}" : null;

    public void Dispose()
    {
        _shutdown.Cancel();
        _shutdown.Dispose();
    }
}
