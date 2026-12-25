using System;
using System.Collections.Generic;
using System.Globalization;

namespace EmbyDownloadsSync.Core.Domain;

// A job either lists its items, or selects them dynamically through Category and an optional ParentId.
public sealed class DownloadJob
{
    private const string OriginalQuality = "original";

    public long? Id { get; set; }

    public string TargetId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public long? UserId { get; set; }

    public long? ParentId { get; set; }

    public IList<long> RequestedItemIds { get; set; } = new List<long>();

    public string Category { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public bool? UnwatchedOnly { get; set; }

    public bool? SyncNewContent { get; set; }

    public int? ItemLimit { get; set; }

    public int? Bitrate { get; set; }

    public string Quality { get; set; } = string.Empty;

    public string Profile { get; set; } = string.Empty;

    public string Container { get; set; } = string.Empty;

    public string VideoCodec { get; set; } = string.Empty;

    public string AudioCodec { get; set; } = string.Empty;

    public DateTime? DateCreatedUtc { get; set; }

    // Emby stores its standard choices as a numeric quality such as "4000000" and leaves the bitrate empty.
    public int? GetEffectiveBitrate()
    {
        if (Bitrate.HasValue) return Bitrate;
        if (string.Equals(Quality, OriginalQuality, StringComparison.OrdinalIgnoreCase)) return int.MaxValue;
        return int.TryParse(Quality, NumberStyles.None, CultureInfo.InvariantCulture, out var bitrate) ? bitrate : (int?)null;
    }

    public DownloadJob CopyTo(string targetId) => new DownloadJob
    {
        TargetId = targetId,
        Name = Name,
        UserId = UserId,
        ParentId = ParentId,
        RequestedItemIds = new List<long>(RequestedItemIds),
        Category = Category,
        UnwatchedOnly = UnwatchedOnly,
        SyncNewContent = SyncNewContent,
        ItemLimit = ItemLimit,
        Bitrate = Bitrate,
        Quality = Quality,
        Profile = Profile,
        Container = Container,
        VideoCodec = VideoCodec,
        AudioCodec = AudioCodec,
    };
}
