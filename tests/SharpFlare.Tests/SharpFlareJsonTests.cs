using System.Text;
using System.Text.Json;
using SharpFlare.Internal;
using Xunit;

namespace SharpFlare.Tests;

public sealed class SharpFlareJsonTests
{
    [Fact]
    public void WriteObject_WritesExpectedJsonObject()
    {
        var json = SharpFlareJson.WriteObject(w =>
        {
            w.WriteNumber("cacheTtl"u8, 60);
            w.WriteBoolean("cacheEverything"u8, true);
            w.WriteString("cacheKey"u8, "page:/home");
        });

        Assert.Equal("""{"cacheTtl":60,"cacheEverything":true,"cacheKey":"page:/home"}""", json);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("line1\nline2\t\"quoted\"\\slash")]
    [InlineData("émoji 🔥")]
    [InlineData("")]
    public void WriteString_AndReadStringValue_RoundTrip(string input)
    {
        var json = SharpFlareJson.WriteString(input);
        var roundTripped = SharpFlareJson.ReadStringValue(json);

        Assert.Equal(input, roundTripped);
    }

    [Fact]
    public void ReadStringValue_NullLiteral_ReturnsNull()
    {
        Assert.Null(SharpFlareJson.ReadStringValue("null"));
    }

    [Fact]
    public void ReadStringPairs_ParsesHeadersAndQueryPairs()
    {
        const string json = """[["content-type","application/json"],["x-custom","a \"b\" c"],["x-dup","1"],["x-dup","2"]]""";

        var pairs = SharpFlareJson.ReadStringPairs(json);

        Assert.Equal(4, pairs.Count);
        Assert.Equal(new KeyValuePair<string, string>("content-type", "application/json"), pairs[0]);
        Assert.Equal(new KeyValuePair<string, string>("x-custom", "a \"b\" c"), pairs[1]);
        Assert.Equal(new KeyValuePair<string, string>("x-dup", "1"), pairs[2]);
        Assert.Equal(new KeyValuePair<string, string>("x-dup", "2"), pairs[3]);
    }

    [Fact]
    public void ReadStringPairs_EmptyOrMalformedEntries_HandledGracefully()
    {
        Assert.Empty(SharpFlareJson.ReadStringPairs("[]"));
        Assert.Empty(SharpFlareJson.ReadStringPairs("{}"));

        var pairs = SharpFlareJson.ReadStringPairs("""[["only-one"],["k","v","extra-ignored"]]""");
        var single = Assert.Single(pairs);
        Assert.Equal("k", single.Key);
        Assert.Equal("v", single.Value);
    }

    [Fact]
    public void ReadStringDictionary_ReadsStringValuesAndSkipsNonStrings()
    {
        var bytes = Encoding.UTF8.GetBytes("""{"a":"1","nested":{"x":2},"b":"two","n":123}""");
        var reader = new Utf8JsonReader(bytes);
        Assert.True(reader.Read());

        var dict = SharpFlareJson.ReadStringDictionary(ref reader);

        Assert.Equal(2, dict.Count);
        Assert.Equal("1", dict["a"]);
        Assert.Equal("two", dict["b"]);
    }

    [Fact]
    public void ReadStringList_ReadsStringsAndSkipsNonStrings()
    {
        var bytes = Encoding.UTF8.GetBytes("""["a/",123,"b/",null,"c/"]""");
        var reader = new Utf8JsonReader(bytes);
        Assert.True(reader.Read());

        var list = SharpFlareJson.ReadStringList(ref reader);

        Assert.Equal(["a/", "b/", "c/"], list);
    }

    [Fact]
    public void CfRequestProperties_FromJson_ParsesAllKnownFieldsAndSkipsUnknown()
    {
        const string json = """
            {
              "asn": 13335,
              "asOrganization": "Cloudflare",
              "colo": "SJC",
              "country": "US",
              "city": "San Jose",
              "continent": "NA",
              "latitude": "37.3382",
              "longitude": "-121.8863",
              "postalCode": "95113",
              "region": "California",
              "regionCode": "CA",
              "timezone": "America/Los_Angeles",
              "httpProtocol": "HTTP/3",
              "tlsVersion": "TLSv1.3",
              "tlsCipher": "AEAD-AES128-GCM-SHA256",
              "extraNested": { "ignored": [1, 2, 3] }
            }
            """;

        var cf = CfRequestProperties.FromJson(json);

        Assert.NotNull(cf);
        Assert.Equal(13335, cf.Asn);
        Assert.Equal("Cloudflare", cf.AsOrganization);
        Assert.Equal("SJC", cf.Colo);
        Assert.Equal("US", cf.Country);
        Assert.Equal("San Jose", cf.City);
        Assert.Equal("NA", cf.Continent);
        Assert.Equal("37.3382", cf.Latitude);
        Assert.Equal("-121.8863", cf.Longitude);
        Assert.Equal("95113", cf.PostalCode);
        Assert.Equal("California", cf.Region);
        Assert.Equal("CA", cf.RegionCode);
        Assert.Equal("America/Los_Angeles", cf.Timezone);
        Assert.Equal("HTTP/3", cf.HttpProtocol);
        Assert.Equal("TLSv1.3", cf.TlsVersion);
        Assert.Equal("AEAD-AES128-GCM-SHA256", cf.TlsCipher);
    }

    [Fact]
    public void CfRequestProperties_FromJson_NonObject_ReturnsNull()
    {
        Assert.Null(CfRequestProperties.FromJson("null"));
        Assert.Null(CfRequestProperties.FromJson("[]"));
    }
}
