namespace SharpFlare.Internal;

/// <summary>
/// Pure path segment splitting and route pattern matching used by <see cref="CfRouter"/>.
/// </summary>
internal static class CfRouteMatcher
{
    /// <summary>
    /// Splits a URL path or route pattern into non-empty segments with leading and trailing slashes trimmed.
    /// </summary>
    /// <param name="path">The path or route pattern to split.</param>
    /// <returns>An array of non-empty path segments, or an empty array for the root path.</returns>
    internal static string[] SplitSegments(string path)
    {
        var trimmed = path.Trim('/');
        if (trimmed.Length == 0) return [];
        return trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Attempts to match request path segments against route pattern segments, extracting decoded parameters.
    /// </summary>
    /// <param name="patternSegments">The pre-split route pattern segments (supporting literals, <c>:param</c>, <c>{param}</c>, and <c>*wildcard</c>).</param>
    /// <param name="pathSegments">The pre-split incoming request path segments.</param>
    /// <param name="decodeSegment">A function used to percent-decode captured path segments containing <c>%</c>.</param>
    /// <param name="parameters">When this method returns <see langword="true"/>, contains the extracted route parameters.</param>
    /// <returns><see langword="true"/> if <paramref name="pathSegments"/> matches <paramref name="patternSegments"/>; otherwise, <see langword="false"/>.</returns>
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
