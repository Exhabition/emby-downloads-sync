using System;
using System.Collections.Generic;
using System.Linq;
using Emby.Web.GenericEdit.Common;
using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Plugin.Services;

namespace EmbyDownloadsSync.Plugin.UI.Dashboard;

// Devices that a saved route uses but Emby no longer reports stay available, so that editing a route never drops
// them.
internal sealed class DeviceDirectory
{
    private readonly List<Entry> entries;

    public DeviceDirectory(IEnumerable<DeviceDescriptor> devices, IEnumerable<SyncRoute> routes)
    {
        entries = devices
            .GroupBy(device => device.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => new Entry(group.OrderByDescending(device => device.LastActivityUtc).First()))
            .ToList();
        var configuredIds = routes
            .SelectMany(route => route.SourceDeviceIds
                .Concat(route.TargetDeviceIds)
                .Concat(route.ExplicitEdges.SelectMany(edge => new[] { edge.SourceDeviceId, edge.TargetDeviceId })))
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase);
        entries.AddRange(configuredIds.Where(id => Find(id) == null).Select(id => new Entry(id)).ToList());

        foreach (var sameName in entries.GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
            foreach (var entry in sameName)
                entry.Name = $"{entry.Name} ({entry.Id})";
    }

    public string GetName(string deviceId) => Find(deviceId)?.Name ?? deviceId;

    public string GetNameOrId(string deviceId, char separator)
    {
        var name = GetName(deviceId);
        return name.IndexOf(separator) < 0 ? name : deviceId;
    }

    public string ResolveId(string nameOrId)
    {
        var text = nameOrId.Trim();
        var match = Find(text) ?? entries.FirstOrDefault(entry => string.Equals(entry.Name, text, StringComparison.OrdinalIgnoreCase));
        return match?.Id ?? throw new FormatException($"There is no download device named '{text}'.");
    }

    public List<EditorSelectOption> ToSelectOptions() => entries
        .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
        .Select(entry => new EditorSelectOption(
            entry.Id,
            DisplayText.WithoutMarkup(entry.Detail.Length == 0 ? entry.Name : $"{entry.Name} · {entry.Detail}"),
            toolTip: DisplayText.WithoutMarkup(entry.ToolTip))
        {
            ShortName = DisplayText.WithoutMarkup(entry.Name),
        })
        .ToList();

    private Entry? Find(string deviceId) => entries.FirstOrDefault(entry => string.Equals(entry.Id, deviceId, StringComparison.OrdinalIgnoreCase));

    private sealed class Entry
    {
        public Entry(DeviceDescriptor device)
        {
            Id = device.Id;
            Name = string.IsNullOrWhiteSpace(device.Name) ? device.Id : device.Name.Trim();
            Detail = string.Join(", ", new[] { device.AppName, device.LastUserName }.Where(value => !string.IsNullOrWhiteSpace(value)));
            ToolTip = $"Device ID: {device.Id}" + (device.LastActivityUtc.HasValue ? $". Last active {device.LastActivityUtc.Value:yyyy-MM-dd}." : string.Empty);
        }

        public Entry(string unavailableDeviceId)
        {
            Id = unavailableDeviceId;
            Name = unavailableDeviceId;
            Detail = "not available";
            ToolTip = "Emby does not report this device as able to download.";
        }

        public string Id { get; }

        public string Name { get; set; }

        public string Detail { get; }

        public string ToolTip { get; }
    }
}
