#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =============================================================================

using FluentAssertions;
using GrpcWebBridge.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

/// <summary>
/// Tests for the <see cref="RouteHeaderTransformMiddleware"/>.
/// </summary>
public sealed class RouteHeaderTransformMiddlewareTests
{
    /// <summary>
    /// Creates a <see cref="RouteHeaderTransformMiddleware"/> that uses <paramref name="next"/>.
    /// </summary>
    /// <param name="next">The downstream middleware delegate.</param>
    /// <returns>A new middleware instance.</returns>
    private static RouteHeaderTransformMiddleware CreateMiddleware(RequestDelegate next)
        => new(next, NullLogger<RouteHeaderTransformMiddleware>.Instance);

    /// <summary>
    /// Creates a GET <see cref="DefaultHttpContext"/> for <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The request path.</param>
    /// <returns>A new <see cref="DefaultHttpContext"/>.</returns>
    private static DefaultHttpContext CreateContext(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        return context;
    }

    /// <summary>
    /// Sends a GET request for <paramref name="path"/> through an in-memory server that runs the
    /// transform middleware with <paramref name="hooks"/> in front of <paramref name="downstream"/>.
    /// Used where response headers must be written the way a real server writes them, so that
    /// <c>OnStarting</c> callbacks fire.
    /// </summary>
    /// <param name="path">The request path.</param>
    /// <param name="hooks">The hooks registered with the middleware.</param>
    /// <param name="downstream">The downstream handler that writes the response.</param>
    /// <returns>The response received by the client.</returns>
    private static async Task<HttpResponseMessage> SendThroughServerAsync(
        string path,
        IEnumerable<IRouteHeaderTransformHook> hooks,
        RequestDelegate downstream)
    {
        using var host = new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    foreach (var hook in hooks)
                    {
                        services.AddSingleton(hook);
                    }
                })
                .Configure(app => app.UseRouteHeaderTransforms().Run(downstream)))
            .Build();

        await host.StartAsync();
        using var client = host.GetTestClient();
        return await client.GetAsync(path);
    }

    /// <summary>
    /// Verifies that a response header set by a hook is present when the downstream handler writes a body.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_DownstreamWritesBody_ResponseHeaderAdded()
    {
        var hook = new FakeHook("/api")
        {
            OnResponse = (headers, _) =>
            {
                headers["X-Transformed"] = "yes";
                return Task.CompletedTask;
            }
        };

        var response = await SendThroughServerAsync(
            "/api/bridge/invoke",
            [hook],
            context => context.Response.WriteAsync("ok"));

        response.Headers.GetValues("X-Transformed").Should().ContainSingle().Which.Should().Be("yes");
    }

    /// <summary>
    /// Verifies that a hook with a prefix runs for an exact match and for a path below a segment boundary.
    /// </summary>
    /// <param name="path">The request path.</param>
    [Theory]
    [InlineData("/api")]
    [InlineData("/api/bridge/invoke")]
    [InlineData("/API/bridge")]
    public async Task InvokeAsync_PathOnPrefixSegment_HookRuns(string path)
    {
        var hook = new FakeHook("/api");
        var context = CreateContext(path);
        var middleware = CreateMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, [hook]);

        hook.RequestCalls.Should().Be(1);
    }

    /// <summary>
    /// Verifies that a prefix does not match a path that only shares its leading characters, such as "/apiv2".
    /// </summary>
    /// <param name="path">The request path.</param>
    [Theory]
    [InlineData("/apiv2/bridge/invoke")]
    [InlineData("/apix")]
    [InlineData("/other/api")]
    public async Task InvokeAsync_PathNotOnPrefixSegment_HookDoesNotRun(string path)
    {
        var hook = new FakeHook("/api")
        {
            OnResponse = (headers, _) =>
            {
                headers["X-Transformed"] = "yes";
                return Task.CompletedTask;
            }
        };

        var response = await SendThroughServerAsync(
            path,
            [hook],
            context => context.Response.WriteAsync("ok"));

        hook.RequestCalls.Should().Be(0);
        response.Headers.Contains("X-Transformed").Should().BeFalse();
    }

    /// <summary>
    /// Verifies that gRPC metadata added by a hook is stored in <see cref="HttpContext.Items"/>
    /// under <see cref="RouteHeaderTransformConstants.GrpcMetadataKey"/>.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_HookAddsMetadata_StoredInHttpContextItems()
    {
        var hook = new FakeHook(null)
        {
            OnRequest = (_, metadata, _) =>
            {
                metadata["tenant"] = "acme";
                return Task.CompletedTask;
            }
        };
        var context = CreateContext("/anything");
        var middleware = CreateMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, [hook]);

        var metadata = context.Items[RouteHeaderTransformConstants.GrpcMetadataKey]
            as Dictionary<string, string>;
        metadata.Should().NotBeNull();
        metadata!.Should().ContainKey("tenant").WhoseValue.Should().Be("acme");
    }

    /// <summary>
    /// Verifies that a failing hook does not stop the remaining hooks from running,
    /// both for response transforms and for request transforms.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_OneHookThrows_OtherHooksStillRun()
    {
        var failingRequest = new FakeHook(null)
        {
            OnRequest = (_, _, _) => throw new InvalidOperationException("request boom")
        };
        var failingResponse = new FakeHook(null)
        {
            OnResponse = (_, _) => throw new InvalidOperationException("response boom")
        };
        var healthy = new FakeHook(null)
        {
            OnResponse = (headers, _) =>
            {
                headers["X-Healthy"] = "yes";
                return Task.CompletedTask;
            }
        };

        var response = await SendThroughServerAsync(
            "/anything",
            [failingRequest, failingResponse, healthy],
            context => context.Response.WriteAsync("ok"));

        failingRequest.RequestCalls.Should().Be(1);
        response.Headers.GetValues("X-Healthy").Should().ContainSingle().Which.Should().Be("yes");
    }

    /// <summary>
    /// Test double for <see cref="IRouteHeaderTransformHook"/> that records calls and runs optional delegates.
    /// </summary>
    private sealed class FakeHook : IRouteHeaderTransformHook
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="FakeHook"/> class.
        /// </summary>
        /// <param name="routePrefix">The route prefix this hook matches, or <c>null</c> for all routes.</param>
        public FakeHook(string? routePrefix)
        {
            RoutePrefix = routePrefix;
        }

        /// <inheritdoc/>
        public string? RoutePrefix { get; }

        /// <summary>
        /// Number of times <see cref="TransformRequestAsync"/> was invoked.
        /// </summary>
        public int RequestCalls { get; private set; }

        /// <summary>
        /// Optional request transform delegate.
        /// </summary>
        public Func<IHeaderDictionary, Dictionary<string, string>, CancellationToken, Task>? OnRequest { get; init; }

        /// <summary>
        /// Optional response transform delegate.
        /// </summary>
        public Func<IHeaderDictionary, CancellationToken, Task>? OnResponse { get; init; }

        /// <inheritdoc/>
        public Task TransformRequestAsync(
            IHeaderDictionary requestHeaders,
            Dictionary<string, string> grpcMetadata,
            CancellationToken cancellationToken)
        {
            RequestCalls++;
            return OnRequest?.Invoke(requestHeaders, grpcMetadata, cancellationToken) ?? Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task TransformResponseAsync(
            IHeaderDictionary responseHeaders,
            CancellationToken cancellationToken)
            => OnResponse?.Invoke(responseHeaders, cancellationToken) ?? Task.CompletedTask;
    }
}
