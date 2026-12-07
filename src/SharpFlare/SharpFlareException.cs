namespace SharpFlare;

/// <summary>
/// Represents an error raised by a SharpFlare binding or Cloudflare Workers runtime operation.
/// </summary>
public class SharpFlareException : Exception
{
    public SharpFlareException(string message) : base(message) { }
    public SharpFlareException(string message, Exception innerException) : base(message, innerException) { }
}
