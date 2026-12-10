using System.Text;
using System.Text.Json;
using SharpFlare.Internal;

namespace SharpFlare;

/// <summary>
/// Cloudflare-specific properties about an incoming request (<c>request.cf</c>, corresponding to
/// <c>IncomingRequestCfProperties</c>) provided by Cloudflare's global network, including edge datacenter (colo),
/// geolocation, ASN, HTTP protocol, and TLS details.
/// </summary>
/// <remarks>
/// These properties are populated on inbound requests handled by Cloudflare Workers. The <c>request.cf</c> object
/// is not available in the Cloudflare Workers dashboard or Playground preview editor.
/// </remarks>
public sealed class CfRequestProperties
{
    /// <summary>
    /// Gets the Autonomous System Number (ASN) of the incoming request (for example, <c>395747</c>).
    /// </summary>
    public long? Asn { get; init; }

    /// <summary>
    /// Gets the organization that owns the ASN of the incoming request (for example, <c>"Google Cloud"</c>).
    /// </summary>
    public string? AsOrganization { get; init; }

    /// <summary>
    /// Gets the three-letter IATA airport code of the Cloudflare data center that received the request (for example, <c>"DFW"</c>).
    /// </summary>
    public string? Colo { get; init; }

    /// <summary>
    /// Gets the two-letter ISO 3166-1 alpha-2 country code of the incoming request, matching the <c>CF-IPCountry</c> header
    /// (for example, <c>"US"</c>).
    /// </summary>
    public string? Country { get; init; }

    /// <summary>
    /// Gets the city associated with the incoming request (for example, <c>"Austin"</c>).
    /// </summary>
    public string? City { get; init; }

    /// <summary>
    /// Gets the two-letter continent code of the incoming request (for example, <c>"NA"</c>).
    /// </summary>
    public string? Continent { get; init; }

    /// <summary>
    /// Gets the latitude of the incoming request as a decimal string (for example, <c>"30.27130"</c>).
    /// </summary>
    public string? Latitude { get; init; }

    /// <summary>
    /// Gets the longitude of the incoming request as a decimal string (for example, <c>"-97.74260"</c>).
    /// </summary>
    public string? Longitude { get; init; }

    /// <summary>
    /// Gets the postal code associated with the incoming request (for example, <c>"78701"</c>).
    /// </summary>
    public string? PostalCode { get; init; }

    /// <summary>
    /// Gets the ISO 3166-2 name for the first-level region associated with the IP address of the incoming request,
    /// if known (for example, <c>"Texas"</c>).
    /// </summary>
    public string? Region { get; init; }

    /// <summary>
    /// Gets the ISO 3166-2 code for the first-level region associated with the IP address of the incoming request,
    /// if known (for example, <c>"TX"</c>).
    /// </summary>
    public string? RegionCode { get; init; }

    /// <summary>
    /// Gets the IANA time zone name of the incoming request (for example, <c>"America/Chicago"</c>).
    /// </summary>
    public string? Timezone { get; init; }

    /// <summary>
    /// Gets the HTTP protocol version used by the incoming request (for example, <c>"HTTP/2"</c>).
    /// </summary>
    public string? HttpProtocol { get; init; }

    /// <summary>
    /// Gets the TLS version of the client connection to Cloudflare (for example, <c>"TLSv1.3"</c>).
    /// </summary>
    public string? TlsVersion { get; init; }

    /// <summary>
    /// Gets the TLS cipher suite used for the client connection to Cloudflare (for example, <c>"AEAD-AES128-GCM-SHA256"</c>).
    /// </summary>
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
