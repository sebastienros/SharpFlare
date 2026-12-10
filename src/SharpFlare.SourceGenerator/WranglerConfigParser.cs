using System;
using System.Collections.Generic;
using System.Text;

namespace SharpFlare.SourceGenerator;

internal enum WranglerBindingKind
{
    Var,
    Kv,
    R2,
    D1,
    DurableObject,
    Queue,
    Service,
    Ai,
    Vectorize,
    Hyperdrive,
    Assets,
}

internal sealed class WranglerBindingInfo
{
    public WranglerBindingKind Kind { get; }
    public string Name { get; }

    public WranglerBindingInfo(WranglerBindingKind kind, string name)
    {
        Kind = kind;
        Name = name;
    }
}

internal sealed class WranglerConfigInfo
{
    public List<WranglerBindingInfo> Bindings { get; } = new();
    public HashSet<string> LocalDurableObjectClassNames { get; } = new(StringComparer.Ordinal);
}

internal static class WranglerConfigParser
{
    public static WranglerConfigInfo? Parse(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return null;

        try
        {
            var stripped = StripCommentsAndTrailingCommas(content);
            var parser = new JsonParser(stripped);
            if (!parser.TryParseValue(out var root) || root is not JsonObj obj)
                return null;

            var info = new WranglerConfigInfo();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            void AddBinding(WranglerBindingKind kind, string? name)
            {
                if (string.IsNullOrWhiteSpace(name)) return;
                if (seen.Add(name!))
                {
                    info.Bindings.Add(new WranglerBindingInfo(kind, name!));
                }
            }

            if (obj.TryGetObj("vars", out var varsObj))
            {
                foreach (var kv in varsObj.Properties)
                {
                    AddBinding(WranglerBindingKind.Var, kv.Key);
                }
            }

            if (obj.TryGetArr("kv_namespaces", out var kvArr))
            {
                foreach (var item in kvArr)
                {
                    if (item is JsonObj b) AddBinding(WranglerBindingKind.Kv, b.GetString("binding"));
                }
            }

            if (obj.TryGetArr("r2_buckets", out var r2Arr))
            {
                foreach (var item in r2Arr)
                {
                    if (item is JsonObj b) AddBinding(WranglerBindingKind.R2, b.GetString("binding"));
                }
            }

            if (obj.TryGetArr("d1_databases", out var d1Arr))
            {
                foreach (var item in d1Arr)
                {
                    if (item is JsonObj b) AddBinding(WranglerBindingKind.D1, b.GetString("binding"));
                }
            }

            if (obj.TryGetObj("durable_objects", out var doObj) && doObj.TryGetArr("bindings", out var doArr))
            {
                foreach (var item in doArr)
                {
                    if (item is JsonObj b)
                    {
                        AddBinding(WranglerBindingKind.DurableObject, b.GetString("name"));
                        var className = b.GetString("class_name");
                        var scriptName = b.GetString("script_name");
                        if (!string.IsNullOrWhiteSpace(className) && string.IsNullOrWhiteSpace(scriptName))
                        {
                            info.LocalDurableObjectClassNames.Add(className!);
                        }
                    }
                }
            }

            if (obj.TryGetObj("queues", out var queuesObj) && queuesObj.TryGetArr("producers", out var prodArr))
            {
                foreach (var item in prodArr)
                {
                    if (item is JsonObj b) AddBinding(WranglerBindingKind.Queue, b.GetString("binding"));
                }
            }

            if (obj.TryGetArr("services", out var svcArr))
            {
                foreach (var item in svcArr)
                {
                    if (item is JsonObj b) AddBinding(WranglerBindingKind.Service, b.GetString("binding"));
                }
            }

            if (obj.TryGetObj("ai", out var aiObj))
            {
                AddBinding(WranglerBindingKind.Ai, aiObj.GetString("binding"));
            }

            if (obj.TryGetArr("vectorize", out var vecArr))
            {
                foreach (var item in vecArr)
                {
                    if (item is JsonObj b) AddBinding(WranglerBindingKind.Vectorize, b.GetString("binding"));
                }
            }

            if (obj.TryGetArr("hyperdrive", out var hdArr))
            {
                foreach (var item in hdArr)
                {
                    if (item is JsonObj b) AddBinding(WranglerBindingKind.Hyperdrive, b.GetString("binding"));
                }
            }

            if (obj.TryGetObj("assets", out var assetsObj))
            {
                AddBinding(WranglerBindingKind.Assets, assetsObj.GetString("binding"));
            }

            return info;
        }
        catch
        {
            return null;
        }
    }

    internal static string StripCommentsAndTrailingCommas(string input)
    {
        // Pass 1: strip // and /* */ comments while respecting string literals.
        var noComments = new StringBuilder(input.Length);
        var inString = false;
        var escaped = false;

        for (var i = 0; i < input.Length; i++)
        {
            var c = input[i];
            if (inString)
            {
                noComments.Append(c);
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }
                continue;
            }

            if (c == '"')
            {
                inString = true;
                noComments.Append(c);
                continue;
            }

            if (c == '/' && i + 1 < input.Length)
            {
                var next = input[i + 1];
                if (next == '/')
                {
                    i += 2;
                    while (i < input.Length && input[i] != '\n' && input[i] != '\r')
                    {
                        i++;
                    }
                    if (i < input.Length)
                    {
                        noComments.Append(input[i]);
                    }
                    continue;
                }

                if (next == '*')
                {
                    i += 2;
                    while (i + 1 < input.Length && !(input[i] == '*' && input[i + 1] == '/'))
                    {
                        i++;
                    }
                    i++;
                    continue;
                }
            }

            noComments.Append(c);
        }

        // Pass 2: strip trailing commas before } or ]
        var text = noComments.ToString();
        var cleaned = new StringBuilder(text.Length);
        inString = false;
        escaped = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                cleaned.Append(c);
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }

            if (c == '"')
            {
                inString = true;
                cleaned.Append(c);
                continue;
            }

            if (c == ',')
            {
                var lookahead = i + 1;
                while (lookahead < text.Length && char.IsWhiteSpace(text[lookahead]))
                {
                    lookahead++;
                }
                if (lookahead < text.Length && (text[lookahead] == '}' || text[lookahead] == ']'))
                {
                    continue;
                }
            }

            cleaned.Append(c);
        }

        return cleaned.ToString();
    }

    private abstract class JsonVal { }

    private sealed class JsonObj : JsonVal
    {
        public List<KeyValuePair<string, JsonVal>> Properties { get; } = new();

        public bool TryGetObj(string name, out JsonObj obj)
        {
            foreach (var kv in Properties)
            {
                if (string.Equals(kv.Key, name, StringComparison.Ordinal) && kv.Value is JsonObj o)
                {
                    obj = o;
                    return true;
                }
            }
            obj = null!;
            return false;
        }

        public bool TryGetArr(string name, out List<JsonVal> arr)
        {
            foreach (var kv in Properties)
            {
                if (string.Equals(kv.Key, name, StringComparison.Ordinal) && kv.Value is JsonArr a)
                {
                    arr = a.Items;
                    return true;
                }
            }
            arr = null!;
            return false;
        }

        public string? GetString(string name)
        {
            foreach (var kv in Properties)
            {
                if (string.Equals(kv.Key, name, StringComparison.Ordinal) && kv.Value is JsonStr s)
                {
                    return s.Value;
                }
            }
            return null;
        }
    }

    private sealed class JsonArr : JsonVal
    {
        public List<JsonVal> Items { get; } = new();
    }

    private sealed class JsonStr : JsonVal
    {
        public string Value { get; }
        public JsonStr(string value) => Value = value;
    }

    private sealed class JsonPrimitive : JsonVal
    {
        public static readonly JsonPrimitive Instance = new();
    }

    private ref struct JsonParser
    {
        private readonly string _src;
        private int _pos;

        public JsonParser(string src)
        {
            _src = src;
            _pos = 0;
        }

        public bool TryParseValue(out JsonVal value)
        {
            SkipWs();
            if (_pos >= _src.Length)
            {
                value = null!;
                return false;
            }

            var c = _src[_pos];
            if (c == '{') return TryParseObj(out value);
            if (c == '[') return TryParseArr(out value);
            if (c == '"')
            {
                if (TryParseString(out var s))
                {
                    value = new JsonStr(s);
                    return true;
                }
                value = null!;
                return false;
            }

            // Primitive (number, true, false, null)
            while (_pos < _src.Length && _src[_pos] != ',' && _src[_pos] != '}' && _src[_pos] != ']' && !char.IsWhiteSpace(_src[_pos]))
            {
                _pos++;
            }
            value = JsonPrimitive.Instance;
            return true;
        }

        private bool TryParseObj(out JsonVal value)
        {
            _pos++; // '{'
            var obj = new JsonObj();
            SkipWs();
            if (_pos < _src.Length && _src[_pos] == '}')
            {
                _pos++;
                value = obj;
                return true;
            }

            while (_pos < _src.Length)
            {
                SkipWs();
                if (_pos >= _src.Length || _src[_pos] != '"')
                {
                    value = null!;
                    return false;
                }
                if (!TryParseString(out var key))
                {
                    value = null!;
                    return false;
                }
                SkipWs();
                if (_pos >= _src.Length || _src[_pos] != ':')
                {
                    value = null!;
                    return false;
                }
                _pos++;
                if (!TryParseValue(out var propVal))
                {
                    value = null!;
                    return false;
                }
                obj.Properties.Add(new KeyValuePair<string, JsonVal>(key, propVal));

                SkipWs();
                if (_pos < _src.Length && _src[_pos] == ',')
                {
                    _pos++;
                    continue;
                }
                if (_pos < _src.Length && _src[_pos] == '}')
                {
                    _pos++;
                    value = obj;
                    return true;
                }
                value = null!;
                return false;
            }

            value = null!;
            return false;
        }

        private bool TryParseArr(out JsonVal value)
        {
            _pos++; // '['
            var arr = new JsonArr();
            SkipWs();
            if (_pos < _src.Length && _src[_pos] == ']')
            {
                _pos++;
                value = arr;
                return true;
            }

            while (_pos < _src.Length)
            {
                if (!TryParseValue(out var item))
                {
                    value = null!;
                    return false;
                }
                arr.Items.Add(item);

                SkipWs();
                if (_pos < _src.Length && _src[_pos] == ',')
                {
                    _pos++;
                    continue;
                }
                if (_pos < _src.Length && _src[_pos] == ']')
                {
                    _pos++;
                    value = arr;
                    return true;
                }
                value = null!;
                return false;
            }

            value = null!;
            return false;
        }

        private bool TryParseString(out string value)
        {
            _pos++; // '"'
            var sb = new StringBuilder();
            while (_pos < _src.Length)
            {
                var c = _src[_pos++];
                if (c == '"')
                {
                    value = sb.ToString();
                    return true;
                }
                if (c == '\\')
                {
                    if (_pos >= _src.Length)
                    {
                        value = string.Empty;
                        return false;
                    }
                    var esc = _src[_pos++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_pos + 4 <= _src.Length && int.TryParse(_src.Substring(_pos, 4), System.Globalization.NumberStyles.HexNumber, null, out var code))
                            {
                                sb.Append((char)code);
                                _pos += 4;
                            }
                            break;
                        default:
                            sb.Append(esc);
                            break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            value = string.Empty;
            return false;
        }

        private void SkipWs()
        {
            while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos]))
            {
                _pos++;
            }
        }
    }
}
