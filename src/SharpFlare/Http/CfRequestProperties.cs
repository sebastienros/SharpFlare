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

    internal static CfRequestProperties FromDto(CfRequestPropertiesDto dto) => new()
    {
        Asn = dto.Asn,
        AsOrganization = dto.AsOrganization,
        Colo = dto.Colo,
        Country = dto.Country,
        City = dto.City,
        Continent = dto.Continent,
        Latitude = dto.Latitude,
        Longitude = dto.Longitude,
        PostalCode = dto.PostalCode,
        Region = dto.Region,
        RegionCode = dto.RegionCode,
        Timezone = dto.Timezone,
        HttpProtocol = dto.HttpProtocol,
        TlsVersion = dto.TlsVersion,
        TlsCipher = dto.TlsCipher,
    };
}
