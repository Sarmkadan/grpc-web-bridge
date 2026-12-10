#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =============================================================================

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace GrpcWebBridge.Middleware;

/// <summary>
/// Read-only request body wrapper that throws <see cref="BadHttpRequestException"/>
/// with status <c>413 Payload Too Large</c> once more than the configured number of bytes
/// has been read. Used when the server cannot apply the limit itself.
/// The inner stream is not disposed; its lifetime stays with the server.
/// </summary>
internal sealed class LimitedRequestBodyStream : Stream
{
    private readonly Stream _inner;
    private readonly long _limit;
    private long _bytesRead;

    /// <summary>
    /// Creates a new instance of <see cref="LimitedRequestBodyStream"/>.
    /// </summary>
    /// <param name="inner">The request body to read from.</param>
    /// <param name="limit">Maximum number of bytes that may be read, in bytes. Must be positive.</param>
    public LimitedRequestBodyStream(Stream inner, long limit)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _limit = limit;
    }

    /// <inheritdoc/>
    public override bool CanRead => _inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
        => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        var read = _inner.Read(buffer);
        AccountFor(read);
        return read;
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        AccountFor(read);
        return read;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private void AccountFor(int read)
    {
        _bytesRead += read;
        if (_bytesRead > _limit)
        {
            throw new BadHttpRequestException(
                $"Request body exceeds the maximum allowed {_limit} bytes.",
                StatusCodes.Status413PayloadTooLarge);
        }
    }
}
