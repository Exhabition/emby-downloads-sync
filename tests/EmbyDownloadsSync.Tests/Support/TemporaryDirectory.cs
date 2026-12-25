namespace EmbyDownloadsSync.Tests.Support;

internal sealed class TemporaryDirectory : IDisposable
{
    public string FullPath { get; } = Directory.CreateTempSubdirectory("emby-downloads-sync-").FullName;

    public void Dispose() => Directory.Delete(FullPath, true);
}
