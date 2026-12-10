#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =============================================================================

using System.Text.Json;
using FluentAssertions;
using GrpcWebBridge.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

/// <summary>
/// Tests for the <see cref="MaxBodySizeMiddleware"/>.
/// </summary>
public sealed class MaxBodySizeMiddlewareTests
{
    private const long Limit = 16;

    /// <summary>
    /// Creates a <see cref="MaxBodySizeMiddleware"/> with the test limit and the given <paramref name="next"/>.
    /// </summary>
    /// <param name="next">The next middleware delegate.</param>
    /// <returns>A new middleware instance.</returns>
    private static MaxBodySizeMiddleware CreateMiddleware(RequestDelegate next)
        => new(
            next,
            NullLogger<MaxBodySizeMiddleware>.Instance,
            Options.Create(new MaxBodySizeOptions { MaxRequestBodySizeBytes = Limit }));

    /// <summary>
    /// Creates a POST <see cref="DefaultHttpContext"/> whose body is <paramref name="body"/>.
    /// When <paramref name="contentLength"/> is <c>null</c>, no Content-Length header is set.
    /// </summary>
    /// <param name="body">The request body bytes.</param>
    /// <param name="contentLength">The declared Content-Length, or <c>null</c> for a chunked-style request.</param>
    /// <returns>A new <see cref="DefaultHttpContext"/>.</returns>
    private static DefaultHttpContext CreateContext(byte[] body, long? contentLength)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/bridge/stream";
        context.Request.Body = new MemoryStream(body);
        context.Request.ContentLength = contentLength;
        context.Response.Body = new MemoryStream();
        return context;
    }

    /// <summary>
    /// Verifies that a request with a Content-Length under the limit reaches the next middleware.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ContentLengthUnderLimit_CallsNext()
    {
        var context = CreateContext(new byte[Limit - 1], Limit - 1);
        var nextCalled = false;
        var middleware = CreateMiddleware(_ => { nextCalled = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Verifies that a Content-Length over the limit returns 413 with the JSON error payload
    /// and does not call the next middleware.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ContentLengthOverLimit_Returns413WithJsonBody()
    {
        var context = CreateContext(new byte[Limit + 1], Limit + 1);
        var nextCalled = false;
        var middleware = CreateMiddleware(_ => { nextCalled = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status413PayloadTooLarge);
        context.Response.ContentType.Should().StartWith("application/json");

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        document.RootElement.GetProperty("error").GetString().Should().Be("Payload Too Large");
        document.RootElement.GetProperty("path").GetString().Should().Be("/api/bridge/stream");
    }

    /// <summary>
    /// Verifies that a chunked body (no Content-Length) larger than the limit is rejected with
    /// <see cref="BadHttpRequestException"/> carrying status 413 when the downstream reads it.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ChunkedBodyOverLimit_RejectsWith413WhenRead()
    {
        var context = CreateContext(new byte[Limit + 1], contentLength: null);
        var middleware = CreateMiddleware(async ctx => await ctx.Request.Body.CopyToAsync(Stream.Null));

        var act = () => middleware.InvokeAsync(context);

        var assertion = await act.Should().ThrowAsync<BadHttpRequestException>();
        assertion.Which.StatusCode.Should().Be(StatusCodes.Status413PayloadTooLarge);
    }

    /// <summary>
    /// Verifies that a chunked body (no Content-Length) within the limit is read in full
    /// and reaches the next middleware without error.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ChunkedBodyUnderLimit_PassesThroughFully()
    {
        var payload = new byte[Limit - 1];
        Array.Fill(payload, (byte)'x');
        var context = CreateContext(payload, contentLength: null);
        var received = new MemoryStream();
        var middleware = CreateMiddleware(async ctx => await ctx.Request.Body.CopyToAsync(received));

        await middleware.InvokeAsync(context);

        received.ToArray().Should().Equal(payload);
    }

    /// <summary>
    /// Verifies that when the server exposes a writable <see cref="IHttpMaxRequestBodySizeFeature"/>,
    /// the limit is applied through it and the request body is not wrapped.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ChunkedWithWritableFeature_SetsServerLimit()
    {
        var context = CreateContext(new byte[Limit], contentLength: null);
        var feature = new FakeMaxBodySizeFeature { IsReadOnly = false };
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(feature);
        var originalBody = context.Request.Body;
        var middleware = CreateMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        feature.MaxRequestBodySize.Should().Be(Limit);
        context.Request.Body.Should().BeSameAs(originalBody);
    }

    /// <summary>
    /// Verifies that a non-positive <c>MaxRequestBodySizeBytes</c> is rejected when the middleware is constructed.
    /// </summary>
    [Fact]
    public void Constructor_NonPositiveLimit_ThrowsArgumentOutOfRangeException()
    {
        var act = () => new MaxBodySizeMiddleware(
            _ => Task.CompletedTask,
            NullLogger<MaxBodySizeMiddleware>.Instance,
            Options.Create(new MaxBodySizeOptions { MaxRequestBodySizeBytes = 0 }));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// Minimal writable <see cref="IHttpMaxRequestBodySizeFeature"/> that records the applied limit.
    /// </summary>
    private sealed class FakeMaxBodySizeFeature : IHttpMaxRequestBodySizeFeature
    {
        /// <inheritdoc/>
        public bool IsReadOnly { get; init; }

        /// <inheritdoc/>
        public long? MaxRequestBodySize { get; set; }
    }
}
