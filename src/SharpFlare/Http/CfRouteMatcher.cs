namespace SharpFlare.Internal;

/// <summary>
/// Pure path segment splitting and route pattern matching used by <see cref="CfRouter"/>.
/// </summary>
internal static class CfRouteMatcher
{
    internal static string[] SplitSegments(string path)
    {
        var trimmed = path.Trim('/');
        if (trimmed.Length == 0) return [];
        return trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries);
    }

    internal static bool TryMatch(
        string[] patternSegments,
        string[] pathSegments,
        Func<string, string> decodeSegment,
        out Dictionary<string, string> parameters)
    {
        parameters = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var i = 0; i < patternSegments.Length; i++)
        {
            var seg = patternSegments[i];
            if (seg.StartsWith('*'))
            {
                var paramName = seg.Length > 1 ? seg[1..] : "wildcard";
                var remainder = i < pathSegments.Length
                    ? string.Join('/', DecodeSegments(pathSegments, i, decodeSegment))
                    : string.Empty;
                parameters[paramName] = remainder;
                return true;
            }

            if (i >= pathSegments.Length) return false;

            if (seg.StartsWith(':') && seg.Length > 1)
            {
                parameters[seg[1..]] = DecodeIfEncoded(pathSegments[i], decodeSegment);
            }
            else if (seg.StartsWith('{') && seg.EndsWith('}') && seg.Length > 2)
            {
                parameters[seg[1..^1]] = DecodeIfEncoded(pathSegments[i], decodeSegment);
            }
            else if (!string.Equals(seg, pathSegments[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return patternSegments.Length == pathSegments.Length;
    }

    private static string DecodeIfEncoded(string segment, Func<string, string> decodeSegment)
        => segment.Contains('%') ? decodeSegment(segment) : segment;

    private static string[] DecodeSegments(string[] segments, int startIndex, Func<string, string> decodeSegment)
    {
        var count = segments.Length - startIndex;
        var decoded = new string[count];
        for (var j = 0; j < count; j++)
        {
            decoded[j] = DecodeIfEncoded(segments[startIndex + j], decodeSegment);
        }
        return decoded;
    }
}
