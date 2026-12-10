using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using SharpFlare.Interop;

namespace SharpFlare;

/// <summary>
/// Represents an uploaded <c>File</c> / <c>Blob</c> entry inside a multipart <see cref="CfFormData"/> payload.
/// </summary>
/// <remarks>
/// File contents are read lazily via <see cref="BodyStream"/>, <see cref="BytesAsync"/>, or <see cref="TextAsync"/>
/// without eagerly copying the file bytes into WebAssembly memory. Disposing the parent <see cref="CfFormData"/>
/// disposes all associated <see cref="CfFormFile"/> instances.
/// </remarks>
public sealed class CfFormFile : IDisposable
{
    private readonly HostHandle _blobHandle;
    private CfBodyStream? _bodyStream;
    private bool _disposed;

    /// <summary>
    /// Gets the multipart form field name associated with this uploaded file.
    /// </summary>
    public string FieldName { get; }

    /// <summary>
    /// Gets the client-supplied file name (<c>File.name</c>, defaulting to <c>"blob"</c> if omitted).
    /// </summary>
    public string FileName { get; }

    /// <summary>
    /// Gets the MIME media type of the uploaded file (<c>Blob.type</c>, defaulting to <c>"application/octet-stream"</c>).
    /// </summary>
    public string ContentType { get; }

    /// <summary>
    /// Gets the size of the uploaded file in bytes (<c>Blob.size</c>).
    /// </summary>
    public long Size { get; }

    internal CfFormFile(string fieldName, string fileName, string contentType, long size, HostHandle blobHandle)
    {
        FieldName = fieldName;
        FileName = fileName;
        ContentType = contentType;
        Size = size;
        _blobHandle = blobHandle;
    }

    /// <summary>
    /// Gets a lazy streaming handle to the file contents, equivalent to <c>file.stream()</c>.
    /// </summary>
    public CfBodyStream BodyStream => _bodyStream ??= new CfBodyStream(CfInterop.BlobGetStream(_blobHandle));

    /// <summary>
    /// Reads the entire uploaded file as a UTF-8 string, equivalent to <c>file.text()</c>.
    /// </summary>
    /// <returns>A task that resolves with the text contents of the file.</returns>
    public Task<string> TextAsync() => CfInterop.BlobTextAsync(_blobHandle);

    /// <summary>
    /// Reads the entire uploaded file into a byte array, equivalent to <c>file.arrayBuffer()</c>.
    /// </summary>
    /// <returns>A task that resolves with the raw bytes of the file.</returns>
    public Task<byte[]> BytesAsync() => CfInterop.BlobBytesAsync(_blobHandle);

    /// <summary>
    /// Releases the underlying JavaScript <c>Blob</c> handle and any opened <see cref="BodyStream"/>.
    /// </summary>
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
/// (corresponding to Fetch <c>FormData</c>) obtained via <see cref="CfRequest.FormDataAsync"/>.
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

    /// <summary>
    /// Gets a dictionary mapping each text form field name to all string values submitted under that name.
    /// </summary>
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

    /// <summary>
    /// Gets all uploaded <see cref="CfFormFile"/> entries contained in this form submission.
    /// </summary>
    public IReadOnlyList<CfFormFile> Files => _allFiles;

    /// <summary>
    /// Returns the first string value associated with the specified text form field, or <see langword="null"/> if absent.
    /// </summary>
    /// <param name="name">The case-sensitive form field name.</param>
    /// <returns>The first field value if present; otherwise, <see langword="null"/>.</returns>
    public string? GetField(string name)
        => _fields.TryGetValue(name, out var list) && list.Count > 0 ? list[0] : null;

    /// <summary>
    /// Returns all string values associated with the specified text form field.
    /// </summary>
    /// <param name="name">The case-sensitive form field name.</param>
    /// <returns>A read-only list of field values, or an empty list if the field is absent.</returns>
    public IReadOnlyList<string> GetFields(string name)
        => _fields.TryGetValue(name, out var list) ? list : Array.Empty<string>();

    /// <summary>
    /// Returns the first uploaded file associated with the specified form field name, or <see langword="null"/> if absent.
    /// </summary>
    /// <param name="name">The case-sensitive form field name.</param>
    /// <returns>The first <see cref="CfFormFile"/> if present; otherwise, <see langword="null"/>.</returns>
    public CfFormFile? GetFile(string name)
        => _files.TryGetValue(name, out var list) && list.Count > 0 ? list[0] : null;

    /// <summary>
    /// Returns all uploaded files associated with the specified form field name.
    /// </summary>
    /// <param name="name">The case-sensitive form field name.</param>
    /// <returns>A read-only list of <see cref="CfFormFile"/> instances, or an empty list if none exist for <paramref name="name"/>.</returns>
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

    /// <summary>
    /// Disposes all <see cref="CfFormFile"/> instances owned by this <see cref="CfFormData"/>.
    /// </summary>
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
