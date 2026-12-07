using SharpFlare.Internal;
using Xunit;

namespace SharpFlare.Tests;

public sealed class CfRouteMatcherTests
{
    [Theory]
    [InlineData("/", new string[0])]
    [InlineData("", new string[0])]
    [InlineData("/hello", new[] { "hello" })]
    [InlineData("/hello/world/", new[] { "hello", "world" })]
    [InlineData("///a//b///c/", new[] { "a", "b", "c" })]
    public void SplitSegments_NormalizesSlashes(string path, string[] expected)
    {
        Assert.Equal(expected, CfRouteMatcher.SplitSegments(path));
    }

    [Fact]
    public void TryMatch_StaticRoute_MatchesExactPathOnly()
    {
        var pattern = CfRouteMatcher.SplitSegments("/api/health");

        Assert.True(CfRouteMatcher.TryMatch(pattern, CfRouteMatcher.SplitSegments("/api/health"), Uri.UnescapeDataString, out var p1));
        Assert.Empty(p1);

        Assert.False(CfRouteMatcher.TryMatch(pattern, CfRouteMatcher.SplitSegments("/api/health/extra"), Uri.UnescapeDataString, out _));
        Assert.False(CfRouteMatcher.TryMatch(pattern, CfRouteMatcher.SplitSegments("/api"), Uri.UnescapeDataString, out _));
        Assert.False(CfRouteMatcher.TryMatch(pattern, CfRouteMatcher.SplitSegments("/API/health"), Uri.UnescapeDataString, out _));
    }

    [Fact]
    public void TryMatch_ColonAndBraceParams_ExtractValues()
    {
        var pattern = CfRouteMatcher.SplitSegments("/orgs/:org/repos/{repo}");
        var path = CfRouteMatcher.SplitSegments("/orgs/sebastienros/repos/SharpFlare");

        var matched = CfRouteMatcher.TryMatch(pattern, path, Uri.UnescapeDataString, out var parameters);

        Assert.True(matched);
        Assert.Equal("sebastienros", parameters["org"]);
        Assert.Equal("SharpFlare", parameters["repo"]);
    }

    [Fact]
    public void TryMatch_UnencodedParam_DoesNotInvokeDecoder()
    {
        var decoderCalls = 0;
        var pattern = CfRouteMatcher.SplitSegments("/users/:id");
        var path = CfRouteMatcher.SplitSegments("/users/alice");

        var matched = CfRouteMatcher.TryMatch(pattern, path, s => { decoderCalls++; return s; }, out var parameters);

        Assert.True(matched);
        Assert.Equal("alice", parameters["id"]);
        Assert.Equal(0, decoderCalls);
    }

    [Fact]
    public void TryMatch_PercentEncodedParam_InvokesDecoder()
    {
        var decoderCalls = 0;
        var pattern = CfRouteMatcher.SplitSegments("/hello/:name");
        var path = CfRouteMatcher.SplitSegments("/hello/Sharp%20Flare%21");

        var matched = CfRouteMatcher.TryMatch(pattern, path, s => { decoderCalls++; return Uri.UnescapeDataString(s); }, out var parameters);

        Assert.True(matched);
        Assert.Equal("Sharp Flare!", parameters["name"]);
        Assert.Equal(1, decoderCalls);
    }

    [Fact]
    public void TryMatch_WildcardCatchAll_CapturesZeroOneOrManySegments()
    {
        var pattern = CfRouteMatcher.SplitSegments("/files/*filepath");

        Assert.True(CfRouteMatcher.TryMatch(pattern, CfRouteMatcher.SplitSegments("/files"), Uri.UnescapeDataString, out var p0));
        Assert.Equal(string.Empty, p0["filepath"]);

        Assert.True(CfRouteMatcher.TryMatch(pattern, CfRouteMatcher.SplitSegments("/files/readme.md"), Uri.UnescapeDataString, out var p1));
        Assert.Equal("readme.md", p1["filepath"]);

        Assert.True(CfRouteMatcher.TryMatch(pattern, CfRouteMatcher.SplitSegments("/files/docs/2026/my%20file.md"), Uri.UnescapeDataString, out var p2));
        Assert.Equal("docs/2026/my file.md", p2["filepath"]);
    }

    [Fact]
    public void TryMatch_UnnamedWildcard_UsesDefaultWildcardKey()
    {
        var pattern = CfRouteMatcher.SplitSegments("/static/*");
        var path = CfRouteMatcher.SplitSegments("/static/js/app.js");

        Assert.True(CfRouteMatcher.TryMatch(pattern, path, Uri.UnescapeDataString, out var parameters));
        Assert.Equal("js/app.js", parameters["wildcard"]);
    }
}
