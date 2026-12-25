using System.Text.Json;
using System.Text.Json.Serialization;
using MediaBrowser.Model.Serialization;
using EmbyJsonOptions = MediaBrowser.Model.Serialization.JsonSerializerOptions;

namespace EmbyDownloadsSync.Tests.Support;

// Mirrors Emby's serializer: enum names, omitted nulls, case-insensitive reads.
internal sealed class TestJsonSerializer : IJsonSerializer
{
    private static readonly System.Text.Json.JsonSerializerOptions Options = new System.Text.Json.JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public void SerializeToStream(object obj, Stream stream) => JsonSerializer.Serialize(stream, obj, obj.GetType(), Options);

    public void SerializeToStream(object obj, Stream stream, EmbyJsonOptions options) => SerializeToStream(obj, stream);

    public void SerializeToFile(object obj, string file)
    {
        using var stream = File.Create(file);
        SerializeToStream(obj, stream);
    }

    public void SerializeToFile(object obj, string file, EmbyJsonOptions options) => SerializeToFile(obj, file);

    public async Task<object> DeserializeFromFileAsync(Type type, string file)
    {
        await using var stream = File.OpenRead(file);
        return (await JsonSerializer.DeserializeAsync(stream, type, Options))!;
    }

    public async Task<T> DeserializeFromFileAsync<T>(string file) where T : class
    {
        await using var stream = File.OpenRead(file);
        return (await JsonSerializer.DeserializeAsync<T>(stream, Options))!;
    }

    public T DeserializeFromFile<T>(string file) where T : class
    {
        using var stream = File.OpenRead(file);
        return DeserializeFromStream<T>(stream);
    }

    public async Task<T> DeserializeFromStreamAsync<T>(Stream stream) =>
        (await JsonSerializer.DeserializeAsync<T>(stream, Options))!;

    public async Task<object> DeserializeFromStreamAsync(Stream stream, Type type) =>
        (await JsonSerializer.DeserializeAsync(stream, type, Options))!;

    public T DeserializeFromStream<T>(Stream stream) => JsonSerializer.Deserialize<T>(stream, Options)!;

    public T DeserializeFromString<T>(string text) => JsonSerializer.Deserialize<T>(text, Options)!;

    public object DeserializeFromStream(Stream stream, Type type) => JsonSerializer.Deserialize(stream, type, Options)!;

    public object DeserializeFromString(string json, Type type) => JsonSerializer.Deserialize(json, type, Options)!;

    public string SerializeToString(object obj) => JsonSerializer.Serialize(obj, obj.GetType(), Options);

    public string SerializeToString(object obj, EmbyJsonOptions options) => SerializeToString(obj);

    public ReadOnlySpan<char> SerializeToSpan(object obj) => SerializeToString(obj).AsSpan();

    public T DeserializeFromSpan<T>(ReadOnlySpan<char> json) => JsonSerializer.Deserialize<T>(json, Options)!;

    public object DeserializeFromSpan(ReadOnlySpan<char> json, Type type) => JsonSerializer.Deserialize(json, type, Options)!;

    public T DeserializeFromBytes<T>(ReadOnlySpan<byte> json) => JsonSerializer.Deserialize<T>(json, Options)!;

    public object DeserializeFromBytes(ReadOnlySpan<byte> json, Type type) => JsonSerializer.Deserialize(json, type, Options)!;

    public void DeserializePartialJsonInto(string json, object target) => throw new NotSupportedException();
}
