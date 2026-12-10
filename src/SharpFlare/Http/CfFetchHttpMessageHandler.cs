using System.Net;

namespace SharpFlare;

/// <summary>
/// An <see cref="HttpMessageHandler"/> implementation that bridges standard .NET <see cref="HttpClient"/>
/// requests to Cloudflare Workers' global <see cref="CfFetch"/> API.
/// </summary>
/// <remarks>
/// Request headers, content headers, and body bytes are forwarded to Cloudflare's <c>fetch()</c>, and response
/// streams are wrapped so disposing the <see cref="HttpResponseMessage"/> releases the underlying <see cref="CfResponse"/>
/// and <see cref="CfBodyStream"/> handles. Individual <c>Set-Cookie</c> headers are preserved without comma-folding.
/// </remarks>
public sealed class CfFetchHttpMessageHandler : HttpMessageHandler
{
    /// <summary>
    /// Optional <see cref="HttpRequestMessage.Options"/> key for specifying Cloudflare cache directives
    /// (<see cref="CfFetchInit.CacheTtl"/>, <see cref="CfFetchInit.CacheEverything"/>, <see cref="CfFetchInit.CacheKey"/>)
    /// on an individual <see cref="HttpRequestMessage"/>.
    /// </summary>
    public static readonly HttpRequestOptionsKey<CfFetchInit> CfFetchOptionsKey = new("SharpFlare.CfFetchInit");

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RequestUri is null)
        {
            throw new InvalidOperationException("HttpRequestMessage.RequestUri must not be null.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        using var cfHeaders = new CfHeaders();
        foreach (var header in request.Headers)
        {
            foreach (var value in header.Value)
            {
                cfHeaders.Append(header.Key, value);
            }
        }

        byte[]? bytesBody = null;
        if (request.Content is not null)
        {
            foreach (var header in request.Content.Headers)
            {
                foreach (var value in header.Value)
                {
                    cfHeaders.Append(header.Key, value);
                }
            }
            bytesBody = await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }

        request.Options.TryGetValue(CfFetchOptionsKey, out var cfOptions);

        var init = new CfFetchInit
        {
            Method = request.Method.Method,
            Headers = cfHeaders,
            BytesBody = bytesBody,
            CacheTtl = cfOptions?.CacheTtl,
            CacheEverything = cfOptions?.CacheEverything,
            CacheKey = cfOptions?.CacheKey,
        };

        var cfResponse = await CfFetch.FetchAsync(request.RequestUri.AbsoluteUri, init).ConfigureAwait(false);
        HttpResponseMessage? httpResponse = null;
        try
        {
            httpResponse = new HttpResponseMessage((HttpStatusCode)cfResponse.Status)
            {
                ReasonPhrase = string.IsNullOrEmpty(cfResponse.StatusText) ? null : cfResponse.StatusText,
                RequestMessage = request,
            };

            var bodyStream = cfResponse.BodyStream;
            if (bodyStream is not null)
            {
                httpResponse.Content = new StreamContent(new DisposingResponseStream(bodyStream, cfResponse));
            }
            else
            {
                httpResponse.Content = new ByteArrayContent(Array.Empty<byte>());
            }

            foreach (var kv in cfResponse.Headers.GetAll())
            {
                if (!httpResponse.Headers.TryAddWithoutValidation(kv.Key, kv.Value))
                {
                    httpResponse.Content.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
                }
            }

            foreach (var setCookie in cfResponse.Headers.GetSetCookie())
            {
                httpResponse.Headers.TryAddWithoutValidation("Set-Cookie", setCookie);
            }

            if (bodyStream is null)
            {
                cfResponse.Dispose();
            }

            return httpResponse;
        }
        catch
        {
            httpResponse?.Dispose();
            cfResponse.Dispose();
            throw;
        }
    }

    private sealed class DisposingResponseStream : Stream
    {
        private readonly CfBodyStream _bodyStream;
        private readonly CfResponse _response;
        private readonly Stream _inner;
        private bool _disposed;

        public DisposingResponseStream(CfBodyStream bodyStream, CfResponse response)
        {
            _bodyStream = bodyStream;
            _response = response;
            _inner = bodyStream.AsStream();
        }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (!_disposed && disposing)
            {
                _disposed = true;
                _inner.Dispose();
                _bodyStream.Dispose();
                _response.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
