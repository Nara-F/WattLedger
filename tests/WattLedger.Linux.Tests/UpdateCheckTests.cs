using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using WattLedger.Core.Engine;
using WattLedger.Desktop;

namespace WattLedger.Linux.Tests;

public sealed class UpdateCheckTests : IDisposable
{
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            respond(request, token);
    }

    private static readonly string NewTag = $"v{UpdateCheck.Current.Major}.{UpdateCheck.Current.Minor + 10}.0";
    private readonly UpdateTarget Portable = new(UpdateTarget.LinuxZip, Path.GetTempFileName());
    public void Dispose() => File.Delete(Portable.Executable);

    private static HttpResponseMessage Release(string tag, byte[]? data = null, string? name = UpdateTarget.LinuxZip)
    {
        data ??= [1, 2, 3];
        var asset = new
        {
            name,
            state = "uploaded",
            size = data.Length,
            digest = $"sha256:{Convert.ToHexString(SHA256.HashData(data))}",
            browser_download_url = "https://example.org"
        };
        var body = new { tag_name = tag, draft = false, prerelease = false, assets = new[] { asset } };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body)) };
    }

    [Fact]
    public void Legacy_preferences_default_to_manual_and_preserve_unrelated_keys()
    {
        var path = Portable.Executable;
        File.WriteAllText(path, """{"recordAppUsage":true,"theme":"Dark","legacy":17}""");
        var prefs = new RecordingPreference(path);
        Assert.False(prefs.LoadUpdateChecks());
        prefs.SaveUpdateChecks(true);
        Assert.True(new RecordingPreference(path).LoadUpdateChecks());
        Assert.True(prefs.Load());
        Assert.Equal(ThemeMode.Dark, new ThemePreference(path).Load());
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(17, json.RootElement.GetProperty("legacy").GetInt32());
    }

    [Fact]
    public async Task Startup_never_downloads_or_duplicates_manual_checks()
    {
        var response = new TaskCompletionSource<HttpResponseMessage>();
        int calls = 0;
        using var client = new HttpClient(new Handler((_, _) => { calls++; return response.Task; }));
        using var check = new UpdateCheck(client, Portable);
        await check.CheckOnStartupAsync(false);
        Assert.Equal(0, calls);
        var pending = check.CheckOnStartupAsync(true);
        await check.ActivateAsync();
        await check.CheckOnStartupAsync(true);
        response.SetResult(Release(NewTag));
        await pending;
        await check.CheckOnStartupAsync(true);
        Assert.Equal(UpdateState.Available, check.State);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Removed_installation_blocks_both_startup_and_manual_network_requests()
    {
        var requests = 0;
        using var client = new HttpClient(new Handler((_, _) =>
        {
            requests++;
            return Task.FromResult(Release(NewTag));
        }));
        using var check = new UpdateCheck(client, Portable);
        File.Delete(Portable.Executable);
        await check.CheckOnStartupAsync(true);
        await check.ActivateAsync();
        Assert.Equal(UpdateState.InstallationChanged, check.State);
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task External_installation_is_never_overwritten(bool duringDownload)
    {
        int calls = 0;
        using var client = new HttpClient(new Handler((_, _) =>
        {
            if (++calls == 1) return Task.FromResult(Release(NewTag));
            File.WriteAllText(Portable.Executable, "external");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent([1, 2, 3]) });
        }));
        using var check = new UpdateCheck(client, Portable);
        await check.CheckOnStartupAsync(true);
        if (!duringDownload) File.WriteAllText(Portable.Executable, "external");
        await check.ActivateAsync();
        Assert.Equal(UpdateState.InstallationChanged, check.State);
        Assert.False(check.CanActivate);
        Assert.Equal(duringDownload ? 2 : 1, calls);
        Assert.Equal("external", File.ReadAllText(Portable.Executable));
    }

    [AvaloniaFact]
    public async Task Settings_shows_the_update_and_allows_cancelling_in_place()
    {
        var dir = Directory.CreateTempSubdirectory();
        var preference = new RecordingPreference(Path.Combine(dir.FullName, "preferences.json"));
        var language = AppText.CurrentLanguage;
        AppText.Initialize(new LanguagePreference(preference.FilePath));
        AppText.SetLanguage(AppLanguage.SimplifiedChinese);
        using var service = new WattLedgerService(Path.Combine(dir.FullName, "ledger.sqlite"));
        service.Database.Initialize();
        var calls = 0;
        using var client = new HttpClient(new Handler(async (_, token) =>
        {
            if (++calls == 1) return Release(NewTag);
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        }));
        var check = new UpdateCheck(client, Portable);
        var window = new MainWindow(service, false, () => { }, monitorTrayHost: false,
            recordingPreference: preference, updates: check)
        { Width = 780, Height = 720 };
        try
        {
            window.Show();
            await window.ReportRefreshTask;
            Button Find(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
            Find("OpenSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            var action = Find("CheckUpdates");
            Assert.Equal(0, calls);
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("下载并安装", action.Content);
            Assert.Equal(1, calls);
            window.GetVisualDescendants().OfType<ScrollViewer>().Single(v => v.Name == "SettingsPage").ScrollToEnd();
            SettingsPageTests.Capture(window, "update-available");
            var cancelled = new TaskCompletionSource();
            check.Changed += () =>
            {
                if (check.State == UpdateState.Available) cancelled.TrySetResult();
            };
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("取消", action.Content);
            Assert.True(action.IsEnabled);
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
            Assert.Equal("下载并安装", action.Content);
            Assert.Equal(2, calls);
        }
        finally
        {
            await window.DisposeAsync();
            window.Hide();
            AppText.SetLanguage(language);
            AppText.Initialize();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            dir.Delete(true);
        }
    }

    [Fact]
    public async Task Only_checks_on_demand_and_waits_for_download_consent()
    {
        var calls = 0;
        var response = new TaskCompletionSource<HttpResponseMessage>();
        using var client = new HttpClient(new Handler((request, _) =>
        {
            calls++;
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.github.com/repos/Nara-F/WattLedger/releases/latest", request.RequestUri!.AbsoluteUri);
            Assert.Null(request.Content);
            Assert.Equal($"WattLedger/{UpdateCheck.Current}", request.Headers.UserAgent.ToString());
            return response.Task;
        }));
        using var check = new UpdateCheck(client, Portable);
        Assert.Equal(0, calls);
        Assert.Equal(UpdateState.Idle, check.State);
        var pending = check.ActivateAsync();
        Assert.Equal(UpdateState.Checking, check.State);
        await check.ActivateAsync();
        Assert.Equal(1, calls);
        var tag = NewTag;
        response.SetResult(Release(tag));
        await pending;
        Assert.Equal(UpdateState.Available, check.State);
        Assert.Equal(1, calls);
        Assert.Contains(tag[1..], check.Label);
    }

    [Theory]
    [InlineData("v0.0.0")]
    [InlineData(null)]
    public async Task Current_or_older_releases_offer_no_download(string? tag)
    {
        using var client = new HttpClient(new Handler((_, _) => Task.FromResult(Release(tag ?? $"v{UpdateCheck.Current}"))));
        using var check = new UpdateCheck(client, Portable);
        await check.ActivateAsync();
        Assert.Equal(UpdateState.Current, check.State);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"tag_name":"v10.0.0","draft":false,"prerelease":true}""")]
    [InlineData("""{"tag_name":"v10.0.0","draft":true,"prerelease":false}""")]
    [InlineData("""{"tag_name":"v10.0.0/path","draft":false,"prerelease":false}""")]
    [InlineData("""{"tag_name":"v10.0.0.1","draft":false,"prerelease":false}""")]
    [InlineData("""{"tag_name":"v10.0","draft":false,"prerelease":false}""")]
    [InlineData("""{"tag_name":"nightly","draft":false,"prerelease":false}""")]
    public async Task Invalid_replies_do_not_report_a_successful_check(string body)
    {
        using var client = new HttpClient(new Handler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) })));
        using var check = new UpdateCheck(client, Portable);
        await check.ActivateAsync();
        Assert.Equal(UpdateState.Failed, check.State);
    }

    [Fact]
    public async Task Connection_errors_and_rate_limits_allow_retry()
    {
        var attempts = 0;
        using var client = new HttpClient(new Handler((_, _) => ++attempts switch
        {
            1 => throw new HttpRequestException(),
            2 => throw new TaskCanceledException(),
            3 => Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)),
            _ => Task.FromResult(Release($"v{UpdateCheck.Current}"))
        }));
        using var check = new UpdateCheck(client, Portable);
        for (var i = 0; i < 3; i++)
        {
            await check.ActivateAsync();
            Assert.Equal(UpdateState.Failed, check.State);
        }
        await check.ActivateAsync();
        Assert.Equal(UpdateState.Current, check.State);
    }

    [Fact]
    public async Task Closing_the_window_cancels_the_request_without_updating_the_ui()
    {
        using var client = new HttpClient(new Handler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Release("v1.0.0");
        }));
        var check = new UpdateCheck(client);
        var changes = 0;
        check.Changed += () => changes++;
        var pending = check.ActivateAsync();
        check.Dispose();
        await pending.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task Verified_zip_replaces_only_the_portable_binary_and_waits_for_restart()
    {
        var dir = Directory.CreateTempSubdirectory();
        var exe = Path.Combine(dir.FullName, "WattLedger.Linux");
        try
        {
            File.WriteAllText(exe, "old");
            using var archive = new MemoryStream();
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
            {
                using (var binary = zip.CreateEntry("WattLedger.Linux").Open()) binary.Write("new"u8);
                using (var other = zip.CreateEntry("../ignore").Open()) other.Write("ignored"u8);
            }
            var data = archive.ToArray();
            var requests = 0;
            using var client = new HttpClient(new Handler((request, _) =>
            {
                requests++;
                if (requests == 1) return Task.FromResult(Release(NewTag, data));
                if (requests == 2)
                {
                    Assert.Equal($"https://github.com/Nara-F/WattLedger/releases/download/{NewTag}/{UpdateTarget.LinuxZip}",
                        request.RequestUri!.AbsoluteUri);
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)
                    {
                        Headers = { Location = new Uri("https://release-assets.githubusercontent.com/asset") }
                    });
                }
                Assert.Equal("release-assets.githubusercontent.com", request.RequestUri!.Host);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
            }));
            using var check = new UpdateCheck(client, Portable with { Executable = exe });
            var states = new List<UpdateState>();
            check.Changed += () => states.Add(check.State);
            await check.ActivateAsync();
            Assert.Equal("old", File.ReadAllText(exe));
            await check.ActivateAsync();
            Assert.Equal(3, requests);
            Assert.Contains(UpdateState.Downloading, states);
            Assert.Contains(UpdateState.Installing, states);
            Assert.Equal(UpdateState.Restart, check.State);
            Assert.Equal("new", File.ReadAllText(exe));
            Assert.Single(dir.GetFiles());
            if (!OperatingSystem.IsWindows())
                Assert.True(File.GetUnixFileMode(exe).HasFlag(UnixFileMode.UserExecute));
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData("https://example.org/other")]
    [InlineData("http://release-assets.githubusercontent.com/asset")]
    [InlineData("https://release-assets.githubusercontent.com.example.org/asset")]
    [InlineData("https://release-assets.githubusercontent.com:8443/asset")]
    [InlineData("truncated")]
    [InlineData("corrupt")]
    public async Task Bad_redirect_size_or_digest_stops_before_installation(string value)
    {
        var calls = 0;
        using var client = new HttpClient(new Handler((_, _) =>
        {
            if (++calls == 1) return Task.FromResult(Release(NewTag));
            var response = value.StartsWith("http", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri(value) } }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(value == "truncated" ? [1, 2] : [2, 1, 3])
                };
            return Task.FromResult(response);
        }));
        using var check = new UpdateCheck(client, Portable);
        var installing = false;
        check.Changed += () => installing |= check.State == UpdateState.Installing;
        await check.ActivateAsync();
        await check.ActivateAsync();
        Assert.False(installing);
        Assert.Equal(2, calls);
        Assert.Equal(UpdateState.VerificationFailed, check.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_or_shutdown_stops_the_download_before_installation(bool shutdown)
    {
        var requests = 0;
        using var client = new HttpClient(new Handler(async (_, token) =>
        {
            if (++requests == 1) return Release(NewTag);
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        }));
        using var check = new UpdateCheck(client, Portable);
        await check.ActivateAsync();
        var downloading = check.ActivateAsync();
        Assert.Equal(UpdateState.Downloading, check.State);
        if (shutdown)
            await check.StopAsync().WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        else
            await check.ActivateAsync();
        await downloading.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        Assert.Equal(shutdown ? UpdateState.Downloading : UpdateState.Available, check.State);
        Assert.Equal(2, requests);
    }

    [Theory]
    [InlineData(UpdateTarget.Debian)]
    [InlineData(UpdateTarget.WindowsZip)]
    [InlineData(UpdateTarget.Setup)]
    public async Task Wrong_platform_is_not_offered(string name)
    {
        using var client = new HttpClient(new Handler((_, _) => Task.FromResult(Release(NewTag, name: name))));
        using var check = new UpdateCheck(client, Portable);
        await check.ActivateAsync();
        Assert.Equal(UpdateState.Failed, check.State);
    }

    [Theory]
    [InlineData(null, 1024)]
    [InlineData("sha256:abcd", 1024)]
    [InlineData("sha256:0000000000000000000000000000000000000000000000000000000000000000", 0)]
    [InlineData("sha256:0000000000000000000000000000000000000000000000000000000000000000", 268435457)]
    public void Missing_digest_or_invalid_size_rejects_the_asset(string? digest, int size)
    {
        var asset = new { name = Portable.Name, state = "uploaded", digest, size };
        var release = JsonSerializer.SerializeToElement(new { assets = new[] { asset } });
        Assert.Throws<JsonException>(() => UpdatePackage.FromRelease(release, new Version(1, 0, 0), Portable.Name));
    }

    [Fact]
    public async Task Download_can_be_retried_and_invalid_archive_preserves_the_original()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var exe = Path.Combine(dir.FullName, "WattLedger.Linux");
            File.WriteAllText(exe, "old");
            int calls = 0;
            using var client = new HttpClient(new Handler((_, _) => ++calls switch
            {
                1 => Task.FromResult(Release(NewTag)),
                2 => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)),
                _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) })
            }));
            using var check = new UpdateCheck(client, Portable with { Executable = exe });
            await check.ActivateAsync();
            await check.ActivateAsync();
            Assert.Equal(UpdateState.DownloadFailed, check.State);
            await check.ActivateAsync();
            Assert.Equal(UpdateState.VerificationFailed, check.State);
            Assert.Equal("old", File.ReadAllText(exe));
            Assert.Single(dir.GetFiles());
        }
        finally { dir.Delete(true); }
    }
}
