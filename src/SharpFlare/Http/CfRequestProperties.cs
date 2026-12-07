using System.Text;
using System.Text.Json;
using SharpFlare.Internal;

namespace SharpFlare;

/// <summary>
/// Cloudflare-specific request properties (<c>request.cf</c>) such as edge datacenter (colo),
/// geolocation, ASN, HTTP protocol, and TLS details.
/// </summary>
public sealed class CfRequestProperties
{
    public long? Asn { get; init; }
    public string? AsOrganization { get; init; }
    public string? Colo { get; init; }
    public string? Country { get; init; }
    public string? City { get; init; }
    public string? Continent { get; init; }
    public string? Latitude { get; init; }
    public string? Longitude { get; init; }
    public string? PostalCode { get; init; }
    public string? Region { get; init; }
    public string? RegionCode { get; init; }
    public string? Timezone { get; init; }
    public string? HttpProtocol { get; init; }
    public string? TlsVersion { get; init; }
    public string? TlsCipher { get; init; }

    internal static CfRequestProperties? FromJson(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;

        long? asn = null;
        string? asOrg = null, colo = null, country = null, city = null, continent = null;
        string? lat = null, lon = null, postal = null, region = null, regionCode = null;
        string? tz = null, httpProto = null, tlsVer = null, tlsCipher = null;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            if (reader.ValueTextEquals("asn"u8)) { reader.Read(); asn = SharpFlareJson.GetNullableInt64(ref reader); }
            else if (reader.ValueTextEquals("asOrganization"u8)) { reader.Read(); asOrg = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("colo"u8)) { reader.Read(); colo = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("country"u8)) { reader.Read(); country = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("city"u8)) { reader.Read(); city = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("continent"u8)) { reader.Read(); continent = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("latitude"u8)) { reader.Read(); lat = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("longitude"u8)) { reader.Read(); lon = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("postalCode"u8)) { reader.Read(); postal = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("region"u8)) { reader.Read(); region = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("regionCode"u8)) { reader.Read(); regionCode = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("timezone"u8)) { reader.Read(); tz = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("httpProtocol"u8)) { reader.Read(); httpProto = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("tlsVersion"u8)) { reader.Read(); tlsVer = SharpFlareJson.GetNullableString(ref reader); }
            else if (reader.ValueTextEquals("tlsCipher"u8)) { reader.Read(); tlsCipher = SharpFlareJson.GetNullableString(ref reader); }
            else { reader.Read(); reader.Skip(); }
        }

        return new CfRequestProperties
        {
            Asn = asn,
            AsOrganization = asOrg,
            Colo = colo,
            Country = country,
            City = city,
            Continent = continent,
            Latitude = lat,
            Longitude = lon,
            PostalCode = postal,
            Region = region,
            RegionCode = regionCode,
            Timezone = tz,
            HttpProtocol = httpProto,
            TlsVersion = tlsVer,
            TlsCipher = tlsCipher,
        };
    }
}
