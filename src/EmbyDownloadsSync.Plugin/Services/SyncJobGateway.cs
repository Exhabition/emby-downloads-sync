using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EmbyDownloadsSync.Core.Domain;
using MediaBrowser.Controller;
using MediaBrowser.Model.Serialization;

namespace EmbyDownloadsSync.Plugin.Services;

internal interface ISyncJobGateway : IDisposable
{
    Task<IList<DownloadJob>> GetJobsAsync(string apiKey, CancellationToken cancellationToken);

    Task<long> CreateJobAsync(string apiKey, DownloadJob job, CancellationToken cancellationToken);
}

// Emby's plugin SDK does not expose these endpoints.
internal sealed class EmbySyncJobGateway : ISyncJobGateway
{
    private const int ReadAttempts = 3;

    // A create request that timed out may still have succeeded, so repeating it could duplicate the job.
    private const int CreateAttempts = 1;

    private const int LongestErrorDetail = 500;

    private readonly Func<CancellationToken, Task<string>> localApiUrlProvider;
    private readonly IJsonSerializer serializer;
    private readonly HttpClient httpClient;
    private readonly Func<TimeSpan> timeoutProvider;

    public EmbySyncJobGateway(IServerApplicationHost applicationHost, IJsonSerializer serializer, Func<TimeSpan> timeoutProvider)
        : this(applicationHost.GetLocalApiUrl, serializer, timeoutProvider, CreateLocalOnlyHandler())
    {
    }

    internal EmbySyncJobGateway(
        Func<CancellationToken, Task<string>> localApiUrlProvider,
        IJsonSerializer serializer,
        Func<TimeSpan> timeoutProvider,
        HttpMessageHandler handler)
    {
        this.localApiUrlProvider = localApiUrlProvider;
        this.serializer = serializer;
        this.timeoutProvider = timeoutProvider;
        httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public async Task<IList<DownloadJob>> GetJobsAsync(string apiKey, CancellationToken cancellationToken)
    {
        var json = await SendAsync(HttpMethod.Get, apiKey, null, ReadAttempts, cancellationToken).ConfigureAwait(false);
        var result = serializer.DeserializeFromString<SyncJobQueryPayload>(json);
        return (result?.Items ?? new List<SyncJobPayload>()).Select(SyncJobMapper.ToDomain).ToList();
    }

    public async Task<long> CreateJobAsync(string apiKey, DownloadJob job, CancellationToken cancellationToken)
    {
        var body = serializer.SerializeToString(SyncJobMapper.ToRequest(job));
        var json = await SendAsync(HttpMethod.Post, apiKey, body, CreateAttempts, cancellationToken).ConfigureAwait(false);
        var created = string.IsNullOrWhiteSpace(json) ? null : serializer.DeserializeFromString<SyncJobCreationPayload>(json);
        return created?.Job?.Id ?? throw new InvalidOperationException("Emby accepted the request but did not create a job.");
    }

    public void Dispose() => httpClient.Dispose();

    private async Task<string> SendAsync(HttpMethod method, string apiKey, string? json, int maximumAttempts, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("An Emby administrator API key is required. Add one on the Downloads Sync settings page.");
        var url = (await localApiUrlProvider(cancellationToken).ConfigureAwait(false)).TrimEnd('/') + "/Sync/Jobs";
        for (var attempt = 1; ; attempt++)
        {
            var isLastAttempt = attempt == maximumAttempts;
            using var request = CreateRequest(method, url, apiKey, json);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var timeoutDuration = timeoutProvider();
            timeout.CancelAfter(timeoutDuration);
            try
            {
                using var response = await httpClient.SendAsync(request, timeout.Token).ConfigureAwait(false);
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (response.IsSuccessStatusCode) return body;
                if (isLastAttempt || !IsTransient(response.StatusCode)) throw CreateException(response, body);
            }
            catch (HttpRequestException) when (!isLastAttempt)
            {
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                if (isLastAttempt) throw new TimeoutException($"Emby did not answer within {timeoutDuration.TotalSeconds:0} seconds.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(150 * attempt), cancellationToken).ConfigureAwait(false);
        }
    }

    // Requests carry the administrator key, so they must not leave the server through a proxy or a redirect.
    private static HttpClientHandler CreateLocalOnlyHandler() => new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };

    private static HttpRequestMessage CreateRequest(HttpMethod method, string url, string apiKey, string? json)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.TryAddWithoutValidation("X-Emby-Token", apiKey);
        if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return request;
    }

    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode == HttpStatusCode.RequestTimeout || (int)statusCode == 429 || (int)statusCode >= 500;

    private static InvalidOperationException CreateException(HttpResponseMessage response, string body)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
            return new InvalidOperationException("Emby rejected the API key. Check the key on the Downloads Sync settings page.");
        var detail = body.Length > LongestErrorDetail ? body.Substring(0, LongestErrorDetail) : body;
        return new InvalidOperationException($"Emby answered {(int)response.StatusCode} {response.ReasonPhrase}: {detail.Trim()}");
    }
}
