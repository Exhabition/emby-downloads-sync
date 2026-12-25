using System.Net;
using System.Text;
using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Plugin.Services;
using EmbyDownloadsSync.Tests.Support;

namespace EmbyDownloadsSync.Tests;

public sealed class SyncJobGatewayTests
{
    [Fact]
    public async Task GetRetriesTransientResponsesAndReadsTimeoutForEveryAttempt()
    {
        var requests = 0;
        var timeoutReads = 0;
        using var gateway = Gateway(new DelegateHandler(_ =>
        {
            requests++;
            return requests < 3
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : JsonResponse("{\"Items\":[]}");
        }), () =>
        {
            timeoutReads++;
            return TimeSpan.FromSeconds(5);
        });

        var jobs = await gateway.GetJobsAsync("key", CancellationToken.None);

        Assert.Empty(jobs);
        Assert.Equal(3, requests);
        Assert.Equal(3, timeoutReads);
    }

    [Fact]
    public async Task GetRetriesConnectionFailures()
    {
        var requests = 0;
        using var gateway = Gateway(new DelegateHandler(_ => ++requests < 3 ? throw new HttpRequestException("refused") : JsonResponse("{\"Items\":[]}")));

        Assert.Empty(await gateway.GetJobsAsync("key", CancellationToken.None));
        Assert.Equal(3, requests);
    }

    [Fact]
    public async Task CreateNeverRetriesAnAmbiguousFailure()
    {
        var requests = 0;
        using var gateway = Gateway(new DelegateHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }));

        await Assert.ThrowsAsync<InvalidOperationException>(() => gateway.CreateJobAsync("key", new DownloadJob
        {
            TargetId = "tablet",
            Name = "Movie",
            RequestedItemIds = [1],
        }, CancellationToken.None));

        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task RequestsUseEmbysContract()
    {
        HttpRequestMessage? sent = null;
        string? body = null;
        using var gateway = Gateway(new DelegateHandler(request =>
        {
            sent = request;
            body = request.Content!.ReadAsStringAsync().Result;
            return JsonResponse("{\"Job\":{\"Id\":31,\"TargetId\":\"tablet\",\"Status\":\"Queued\"}}");
        }));

        var jobId = await gateway.CreateJobAsync("key", new DownloadJob { TargetId = "tablet", RequestedItemIds = [16], UserId = 1 }, CancellationToken.None);

        Assert.Equal(31, jobId);
        Assert.Equal("http://localhost:8096/Sync/Jobs", sent!.RequestUri!.ToString());
        Assert.Equal("key", Assert.Single(sent.Headers.GetValues("X-Emby-Token")));
        Assert.Contains("\"ItemIds\":\"16\"", body);
        Assert.DoesNotContain("Category", body);
    }

    [Fact]
    public async Task AnEmptyCreateResponseIsAnError()
    {
        using var gateway = Gateway(new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.NoContent)));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => gateway.CreateJobAsync("key", new DownloadJob(), CancellationToken.None));

        Assert.Contains("did not create", exception.Message);
    }

    [Fact]
    public async Task ARejectedKeyIsExplainedWithoutRetrying()
    {
        var requests = 0;
        using var gateway = Gateway(new DelegateHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => gateway.GetJobsAsync("secret-key", CancellationToken.None));

        Assert.Contains("rejected the API key", exception.Message);
        Assert.DoesNotContain("secret-key", exception.Message);
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task ATimeoutIsReportedAsTimeoutAndNotAsCancellation()
    {
        using var gateway = Gateway(new HangingHandler(), () => TimeSpan.FromMilliseconds(20));

        await Assert.ThrowsAsync<TimeoutException>(() => gateway.CreateJobAsync("key", new DownloadJob(), CancellationToken.None));
    }

    [Fact]
    public async Task CancellationStopsAPendingRequest()
    {
        using var gateway = Gateway(new HangingHandler());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gateway.GetJobsAsync("key", cancellation.Token));
    }

    private static EmbySyncJobGateway Gateway(HttpMessageHandler handler, Func<TimeSpan>? timeout = null) => new EmbySyncJobGateway(
        _ => Task.FromResult("http://localhost:8096"),
        new TestJsonSerializer(),
        timeout ?? (() => TimeSpan.FromSeconds(5)),
        handler);

    private static HttpResponseMessage JsonResponse(string json) => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private sealed class DelegateHandler(Func<HttpRequestMessage, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(send(request));
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable");
        }
    }
}
