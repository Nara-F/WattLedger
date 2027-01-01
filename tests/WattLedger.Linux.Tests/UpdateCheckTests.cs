using System.Net;
using WattLedger.Desktop;

namespace WattLedger.Linux.Tests;

public sealed class UpdateCheckTests
{
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            respond(request, token);
    }

    private static HttpResponseMessage Release(string tag) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($$"""{"tag_name":"{{tag}}","draft":false,"prerelease":false,"html_url":"https://example.org"}""")
    };

    [Fact]
    public async Task Only_checks_on_demand_and_uses_the_project_release_page()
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
        using var check = new UpdateCheck(client);
        Assert.Equal(0, calls);
        Assert.Equal(UpdateState.Idle, check.State);
        var pending = check.ActivateAsync();
        Assert.Equal(UpdateState.Checking, check.State);
        await check.ActivateAsync();
        Assert.Equal(1, calls);
        var tag = $"v{UpdateCheck.Current.Major}.{UpdateCheck.Current.Minor + 10}.0";
        response.SetResult(Release(tag));
        await pending;
        Assert.Equal(UpdateState.Available, check.State);
        Assert.Equal($"https://github.com/Nara-F/WattLedger/releases/tag/{tag}", check.ReleaseUrl);
        Assert.Contains(tag[1..], check.Label);
    }

    [Theory]
    [InlineData("v0.0.0")]
    [InlineData(null)]
    public async Task Current_or_older_releases_offer_no_download(string? tag)
    {
        using var client = new HttpClient(new Handler((_, _) => Task.FromResult(Release(tag ?? $"v{UpdateCheck.Current}"))));
        using var check = new UpdateCheck(client);
        await check.ActivateAsync();
        Assert.Equal(UpdateState.Current, check.State);
        Assert.Null(check.ReleaseUrl);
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
        using var check = new UpdateCheck(client);
        await check.ActivateAsync();
        Assert.Equal(UpdateState.Failed, check.State);
        Assert.Null(check.ReleaseUrl);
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
        using var check = new UpdateCheck(client);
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
}
