using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Controller.Devices;
using MediaBrowser.Model.Devices;

namespace EmbyDownloadsSync.Plugin.Services;

public sealed class DeviceDescriptor
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string AppName { get; set; } = string.Empty;

    public string LastUserName { get; set; } = string.Empty;

    public DateTime? LastActivityUtc { get; set; }
}

internal interface IDeviceCatalog
{
    IList<DeviceDescriptor> GetDevices();
}

internal sealed class EmbyDeviceCatalog : IDeviceCatalog
{
    private readonly IDeviceManager deviceManager;

    public EmbyDeviceCatalog(IDeviceManager deviceManager) => this.deviceManager = deviceManager;

    public IList<DeviceDescriptor> GetDevices()
    {
        var result = deviceManager.GetDevices(new DeviceQuery { SupportsSync = true, IncludeIconUrl = false });
        return (result.Items ?? Array.Empty<DeviceInfo>())
            .Where(device => !string.IsNullOrWhiteSpace(device.ReportedDeviceId))
            .Select(device => new DeviceDescriptor
            {
                Id = device.ReportedDeviceId,
                Name = device.Name ?? string.Empty,
                AppName = device.AppName ?? string.Empty,
                LastUserName = device.LastUserName ?? string.Empty,
                LastActivityUtc = device.DateLastActivity.UtcDateTime,
            })
            .ToList();
    }
}
