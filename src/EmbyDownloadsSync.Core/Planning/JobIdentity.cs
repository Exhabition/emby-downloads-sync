using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using EmbyDownloadsSync.Core.Domain;

namespace EmbyDownloadsSync.Core.Planning;

// The name only counts for NameAndContent, because Emby assigns names itself.
public static class JobIdentity
{
    private const string Separator = "\u001f";

    // Empty for ContentOnly when the job requests nothing.
    public static string Key(DownloadJob job, JobMatchMode mode)
    {
        if (job == null) throw new ArgumentNullException(nameof(job));

        var content = ContentKey(job);
        switch (mode)
        {
            case JobMatchMode.ContentOnly:
                return content;
            case JobMatchMode.ContentAndUser:
                return Join(content, Number(job.UserId));
            case JobMatchMode.NameAndContent:
                return Join(content, Text(job.Name));
            case JobMatchMode.Exact:
                return Join(
                    content, Number(job.UserId), Number(job.ParentId), Text(job.Category),
                    Bool(job.UnwatchedOnly), Bool(job.SyncNewContent), Number(job.ItemLimit), Number(job.Bitrate),
                    Text(job.Quality), Text(job.Profile), Text(job.Container), Text(job.VideoCodec), Text(job.AudioCodec));
            default:
                throw new ArgumentOutOfRangeException(nameof(mode));
        }
    }

    public static string Fingerprint(DownloadJob job, JobMatchMode mode)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(Key(job, mode)));
        return string.Concat(bytes.Select(value => value.ToString("x2", CultureInfo.InvariantCulture)));
    }

    private static string ContentKey(DownloadJob job)
    {
        if (job.RequestedItemIds.Count > 0)
            return string.Join(",", job.RequestedItemIds.Distinct().OrderBy(value => value).Select(value => value.ToString(CultureInfo.InvariantCulture)));
        return string.IsNullOrWhiteSpace(job.Category) ? string.Empty : Text(job.Category) + "@" + Number(job.ParentId);
    }

    private static string Join(params string[] parts) => string.Join(Separator, parts);

    private static string Text(string? value) => (value ?? string.Empty).Trim().ToLowerInvariant();

    private static string Number(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Bool(bool? value) => value.HasValue ? (value.Value ? "1" : "0") : string.Empty;
}
