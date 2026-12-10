#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =============================================================================

using FluentAssertions;
using GrpcWebBridge.Domain.Exceptions;
using GrpcWebBridge.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

/// <summary>
/// Tests for the <see cref="CorsHandler"/>.
/// </summary>
public sealed class CorsHandlerTests
{
    private const string AllowedOrigin = "https://app.example.com";
    private const string OtherOrigin = "https://evil.example.net";

    /// <summary>
    /// Creates a <see cref="CorsHandler"/> with the given options and <paramref name="next"/> delegate.
    /// </summary>
    /// <param name="options">The CORS options to use.</param>
    /// <param name="next">The next middleware delegate.</param>
    /// <returns>A new handler instance.</returns>
    private static CorsHandler CreateHandler(CorsHandlerOptions options, RequestDelegate next)
        => new(next, NullLogger<CorsHandler>.Instance, Options.Create(options));

    /// <summary>
    /// Creates a <see cref="DefaultHttpContext"/> with the given method and origin.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="origin">The Origin header value, or <c>null</c> to omit it.</param>
    /// <returns>A new <see cref="DefaultHttpContext"/>.</returns>
    private static DefaultHttpContext CreateContext(string method, string? origin)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = "/api/bridge/invoke";
        if (origin is not null)
        {
            context.Request.Headers.Origin = origin;
        }

        return context;
    }

    /// <summary>
    /// Verifies that a simple request from an allowed origin receives the origin echoed back
    /// together with <c>Vary: Origin</c>, and that the request reaches the next middleware.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_AllowedOrigin_ReflectsOriginAndAddsVaryHeader()
    {
        var options = new CorsHandlerOptions { AllowedOrigins = [AllowedOrigin] };
        var nextCalled = false;
        var handler = CreateHandler(options, _ => { nextCalled = true; return Task.CompletedTask; });
        var context = CreateContext(HttpMethods.Post, AllowedOrigin);

        await handler.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        context.Response.Headers["Access-Control-Allow-Origin"].ToString().Should().Be(AllowedOrigin);
        context.Response.Headers.Vary.ToString().Should().Be("Origin");
        context.Response.Headers.ContainsKey("Access-Control-Allow-Credentials").Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a request from an origin outside the allow-list gets no CORS headers
    /// and still reaches the next middleware.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_DisallowedOrigin_AddsNoCorsHeadersAndCallsNext()
    {
        var options = new CorsHandlerOptions { AllowedOrigins = [AllowedOrigin] };
        var nextCalled = false;
        var handler = CreateHandler(options, _ => { nextCalled = true; return Task.CompletedTask; });
        var context = CreateContext(HttpMethods.Post, OtherOrigin);

        await handler.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        context.Response.Headers.ContainsKey("Access-Control-Allow-Origin").Should().BeFalse();
        context.Response.Headers.ContainsKey("Vary").Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a preflight OPTIONS request from an allowed origin is answered with 204
    /// and does not reach the next middleware.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_PreflightFromAllowedOrigin_Returns204WithoutCallingNext()
    {
        var options = new CorsHandlerOptions { AllowedOrigins = [AllowedOrigin] };
        var nextCalled = false;
        var handler = CreateHandler(options, _ => { nextCalled = true; return Task.CompletedTask; });
        var context = CreateContext(HttpMethods.Options, AllowedOrigin);

        await handler.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status204NoContent);
        nextCalled.Should().BeFalse();
        context.Response.Headers["Access-Control-Allow-Origin"].ToString().Should().Be(AllowedOrigin);
        context.Response.Headers["Access-Control-Allow-Methods"].ToString().Should().Contain("POST");
    }

    /// <summary>
    /// Verifies that a preflight OPTIONS request from a disallowed origin is passed to the next
    /// middleware without CORS headers and is not short-circuited with 204.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_PreflightFromDisallowedOrigin_PassesThroughWithoutCorsHeaders()
    {
        var options = new CorsHandlerOptions { AllowedOrigins = [AllowedOrigin] };
        var nextCalled = false;
        var handler = CreateHandler(options, context =>
        {
            nextCalled = true;
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return Task.CompletedTask;
        });
        var context = CreateContext(HttpMethods.Options, OtherOrigin);

        await handler.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        context.Response.StatusCode.Should().NotBe(StatusCodes.Status204NoContent);
        context.Response.Headers.ContainsKey("Access-Control-Allow-Origin").Should().BeFalse();
        context.Response.Headers.ContainsKey("Access-Control-Allow-Methods").Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a request without an Origin header is not treated as CORS and gets no CORS headers.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_NoOriginHeader_AddsNoCorsHeaders()
    {
        var options = new CorsHandlerOptions { AllowedOrigins = [AllowedOrigin] };
        var nextCalled = false;
        var handler = CreateHandler(options, _ => { nextCalled = true; return Task.CompletedTask; });
        var context = CreateContext(HttpMethods.Get, origin: null);

        await handler.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        context.Response.Headers.ContainsKey("Access-Control-Allow-Origin").Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a wildcard origin without credentials returns <c>*</c> for any origin
    /// and does not add <c>Vary: Origin</c>, since the response does not depend on the request origin.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WildcardWithoutCredentials_ReturnsWildcardAndNoVaryHeader()
    {
        var options = new CorsHandlerOptions { AllowedOrigins = ["*"], AllowCredentials = false };
        var handler = CreateHandler(options, _ => Task.CompletedTask);
        var context = CreateContext(HttpMethods.Post, OtherOrigin);

        await handler.InvokeAsync(context);

        context.Response.Headers["Access-Control-Allow-Origin"].ToString().Should().Be("*");
        context.Response.Headers.ContainsKey("Vary").Should().BeFalse();
        context.Response.Headers.ContainsKey("Access-Control-Allow-Credentials").Should().BeFalse();
    }

    /// <summary>
    /// Verifies that an existing <c>Vary</c> value is kept and <c>Origin</c> is appended once,
    /// even when the response already carries <c>Vary: Origin</c>.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ReflectedOriginWithExistingVary_KeepsExistingAndDoesNotDuplicateOrigin()
    {
        var options = new CorsHandlerOptions { AllowedOrigins = [AllowedOrigin] };
        var handler = CreateHandler(options, _ => Task.CompletedTask);
        var context = CreateContext(HttpMethods.Post, AllowedOrigin);
        context.Response.Headers.Append("Vary", "Accept-Encoding");
        context.Response.Headers.Append("Vary", "origin");

        await handler.InvokeAsync(context);

        var vary = context.Response.Headers.Vary.ToArray();
        vary.Should().Contain("Accept-Encoding");
        vary.Count(v => string.Equals(v, "Origin", StringComparison.OrdinalIgnoreCase)).Should().Be(1);
    }

    /// <summary>
    /// Verifies that allowing credentials with explicit origins sets <c>Access-Control-Allow-Credentials</c>
    /// and reflects only the matching origin.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ExplicitOriginsWithCredentials_SetsCredentialsHeader()
    {
        var options = new CorsHandlerOptions { AllowedOrigins = [AllowedOrigin], AllowCredentials = true };
        var handler = CreateHandler(options, _ => Task.CompletedTask);
        var context = CreateContext(HttpMethods.Post, AllowedOrigin);

        await handler.InvokeAsync(context);

        context.Response.Headers["Access-Control-Allow-Origin"].ToString().Should().Be(AllowedOrigin);
        context.Response.Headers["Access-Control-Allow-Credentials"].ToString().Should().Be("true");
        context.Response.Headers.Vary.ToString().Should().Be("Origin");
    }

    /// <summary>
    /// Verifies that the wildcard origin combined with credentials is rejected at construction,
    /// so the handler never reflects arbitrary origins with credentials.
    /// </summary>
    [Fact]
    public void Constructor_WildcardWithCredentials_ThrowsConfigurationException()
    {
        var options = new CorsHandlerOptions { AllowedOrigins = ["*"], AllowCredentials = true };

        var act = () => CreateHandler(options, _ => Task.CompletedTask);

        act.Should().Throw<ConfigurationException>()
            .WithMessage("*AllowCredentials=true*");
    }
}
