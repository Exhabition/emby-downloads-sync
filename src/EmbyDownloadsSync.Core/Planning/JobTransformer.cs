using EmbyDownloadsSync.Core.Domain;

namespace EmbyDownloadsSync.Core.Planning;

internal static class JobTransformer
{
    public static DownloadJob Apply(DownloadJob source, string targetId, JobTransform transform)
    {
        var result = source.CopyTo(targetId);
        if (transform.OverrideUserId) result.UserId = transform.UserId;
        result.UnwatchedOnly = transform.UnwatchedOnly ?? result.UnwatchedOnly;
        result.SyncNewContent = transform.SyncNewContent ?? result.SyncNewContent;
        result.ItemLimit = transform.ItemLimit ?? result.ItemLimit;
        result.Bitrate = transform.Bitrate ?? result.Bitrate;
        result.Quality = Override(transform.Quality, result.Quality);
        result.Profile = Override(transform.Profile, result.Profile);
        result.Container = Override(transform.Container, result.Container);
        result.VideoCodec = Override(transform.VideoCodec, result.VideoCodec);
        result.AudioCodec = Override(transform.AudioCodec, result.AudioCodec);
        return result;
    }

    private static string Override(string replacement, string value) =>
        string.IsNullOrWhiteSpace(replacement) ? value : replacement.Trim();
}
