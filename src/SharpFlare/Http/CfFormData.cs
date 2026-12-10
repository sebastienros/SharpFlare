using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents an uploaded file inside a multipart <see cref="CfFormData"/> payload.
/// Reads content lazily via <see cref="BodyStream"/>, <see cref="BytesAsync"/>, or <see cref="TextAsync"/>.
/// </summary>
public sealed class CfFormFile : IDisposable
{
    private readonly HostHandle _blobHandle;
    private CfBodyStream? _bodyStream;
    private bool _disposed;

    public string FieldName { get; }
    public string FileName { get; }
    public string ContentType { get; }
    public long Size { get; }

    internal CfFormFile(string fieldName, string fileName, string contentType, long size, HostHandle blobHandle)
    {
        FieldName = fieldName;
        FileName = fileName;
        ContentType = contentType;
        Size = size;
        _blobHandle = blobHandle;
    }

    public CfBodyStream BodyStream => _bodyStream ??= new CfBodyStream(CfInterop.BlobGetStream(_blobHandle));

    public Task<string> TextAsync() => CfInterop.BlobTextAsync(_blobHandle);

    public Task<byte[]> BytesAsync() => CfInterop.BlobBytesAsync(_blobHandle);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _bodyStream?.Dispose();
        _blobHandle.Dispose();
    }
}

/// <summary>
/// Represents parsed <c>multipart/form-data</c> or <c>application/x-www-form-urlencoded</c> form data
/// obtained via <see cref="CfRequest.FormDataAsync"/>.
/// </summary>
public sealed class CfFormData : IDisposable
{
    private readonly Dictionary<string, List<string>> _fields;
    private readonly Dictionary<string, List<CfFormFile>> _files;
    private readonly List<CfFormFile> _allFiles;
    private bool _disposed;

    internal CfFormData(
        Dictionary<string, List<string>> fields,
        Dictionary<string, List<CfFormFile>> files,
        List<CfFormFile> allFiles)
    {
        _fields = fields;
        _files = files;
        _allFiles = allFiles;
    }

    public IReadOnlyDictionary<string, IReadOnlyList<string>> Fields
    {
        get
        {
            var result = new Dictionary<string, IReadOnlyList<string>>(_fields.Count, StringComparer.Ordinal);
            foreach (var kv in _fields)
            {
                result[kv.Key] = kv.Value;
            }
            return result;
        }
    }

    public IReadOnlyList<CfFormFile> Files => _allFiles;

    public string? GetField(string name)
        => _fields.TryGetValue(name, out var list) && list.Count > 0 ? list[0] : null;

    public IReadOnlyList<string> GetFields(string name)
        => _fields.TryGetValue(name, out var list) ? list : Array.Empty<string>();

    public CfFormFile? GetFile(string name)
        => _files.TryGetValue(name, out var list) && list.Count > 0 ? list[0] : null;

    public IReadOnlyList<CfFormFile> GetFiles(string name)
        => _files.TryGetValue(name, out var list) ? list : Array.Empty<CfFormFile>();

    internal static CfFormData FromHost(string metaJson, HostHandle[] blobHandles)
    {
        var fields = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var files = new Dictionary<string, List<CfFormFile>>(StringComparer.Ordinal);
        var allFiles = new List<CfFormFile>();

        var bytes = Encoding.UTF8.GetBytes(metaJson);
        var reader = new Utf8JsonReader(bytes);
        if (reader.Read() && reader.TokenType == JsonTokenType.StartArray)
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType != JsonTokenType.StartObject)
                {
                    reader.Skip();
                    continue;
                }

                string name = string.Empty;
                bool isFile = false;
                string? text = null;
                string fileName = "blob";
                string contentType = "application/octet-stream";
                long size = 0;
                int blobIndex = -1;

                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    if (reader.TokenType != JsonTokenType.PropertyName) continue;
                    if (reader.ValueTextEquals("name"u8)) { reader.Read(); name = SharpFlareJson.GetNullableString(ref reader) ?? string.Empty; }
                    else if (reader.ValueTextEquals("isFile"u8)) { reader.Read(); isFile = SharpFlareJson.GetBoolOrDefault(ref reader); }
                    else if (reader.ValueTextEquals("text"u8)) { reader.Read(); text = SharpFlareJson.GetNullableString(ref reader); }
                    else if (reader.ValueTextEquals("fileName"u8)) { reader.Read(); fileName = SharpFlareJson.GetNullableString(ref reader) ?? "blob"; }
                    else if (reader.ValueTextEquals("contentType"u8)) { reader.Read(); contentType = SharpFlareJson.GetNullableString(ref reader) ?? "application/octet-stream"; }
                    else if (reader.ValueTextEquals("size"u8)) { reader.Read(); size = SharpFlareJson.GetNullableInt64(ref reader) ?? 0; }
                    else if (reader.ValueTextEquals("blobIndex"u8)) { reader.Read(); blobIndex = SharpFlareJson.GetNullableInt32(ref reader) ?? -1; }
                    else { reader.Read(); reader.Skip(); }
                }

                if (!isFile)
                {
                    if (!fields.TryGetValue(name, out var list))
                    {
                        list = [];
                        fields[name] = list;
                    }
                    list.Add(text ?? string.Empty);
                }
                else if (blobIndex >= 0 && blobIndex < blobHandles.Length)
                {
                    var file = new CfFormFile(name, fileName, contentType, size, blobHandles[blobIndex]);
                    allFiles.Add(file);
                    if (!files.TryGetValue(name, out var list))
                    {
                        list = [];
                        files[name] = list;
                    }
                    list.Add(file);
                }
            }
        }

        return new CfFormData(fields, files, allFiles);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var file in _allFiles)
        {
            file.Dispose();
        }
    }
}
