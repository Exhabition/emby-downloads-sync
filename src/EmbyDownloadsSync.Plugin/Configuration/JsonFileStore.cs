using System;
using System.IO;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Serialization;

namespace EmbyDownloadsSync.Plugin.Configuration;

// Callers must not modify the value from Get: after a failed Set, memory and disk would differ.
internal sealed class JsonFileStore<T> where T : class, new()
{
    private readonly object sync = new object();
    private readonly IJsonSerializer serializer;
    private readonly ILogger logger;
    private readonly string filePath;
    private T? cached;

    public JsonFileStore(IJsonSerializer serializer, ILogger logger, string filePath)
    {
        this.serializer = serializer;
        this.logger = logger;
        this.filePath = filePath;
    }

    public T Get()
    {
        lock (sync) return cached ??= Load();
    }

    public void Set(T value)
    {
        if (value == null) throw new ArgumentNullException(nameof(value));
        lock (sync)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            var temporaryPath = filePath + ".tmp";
            using (var stream = File.Create(temporaryPath))
            {
                serializer.SerializeToStream(value, stream, new JsonSerializerOptions { Indent = true });
                stream.Flush(true);
            }

            if (File.Exists(filePath)) File.Replace(temporaryPath, filePath, null);
            else File.Move(temporaryPath, filePath);
            cached = value;
        }
    }

    private T Load()
    {
        if (!File.Exists(filePath)) return new T();
        try
        {
            using var stream = File.OpenRead(filePath);
            return serializer.DeserializeFromStream<T>(stream) ?? new T();
        }
        catch (Exception exception) when (!(exception is IOException || exception is UnauthorizedAccessException))
        {
            var backupPath = $"{filePath}.corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}";
            logger.ErrorException("{0} is not readable. It was moved to {1} and defaults are used instead", exception, filePath, backupPath);
            File.Move(filePath, backupPath);
            return new T();
        }
    }
}
