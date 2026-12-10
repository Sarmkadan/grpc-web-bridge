#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =====================================================================

using System.Text;
using System.Text.Json;
using FluentAssertions;
using GrpcWebBridge.Domain.Exceptions;
using GrpcWebBridge.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

/// <summary>
/// Tests for the ErrorHandlingMiddleware class.
/// </summary>
public sealed class ErrorHandlingMiddlewareTests
{
    /// <summary>
    /// Creates a new instance of the ErrorHandlingMiddleware class.
    /// </summary>
    /// <param name="next">The next middleware in the pipeline.</param>
    /// <returns>A new instance of the ErrorHandlingMiddleware class.</returns>
    private static ErrorHandlingMiddleware CreateMiddleware(RequestDelegate next)
    => new(next, NullLogger<ErrorHandlingMiddleware>.Instance);

    /// <summary>
    /// Creates a new instance of the DefaultHttpContext class.
    /// </summary>
    /// <returns>A new instance of the DefaultHttpContext class.</returns>
    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.Request.Path = "/grpc/test";
        context.TraceIdentifier = "trace-123";
        return context;
    }

    /// <summary>
    /// Executes the ErrorHandlingMiddleware class and returns the status code and response body.
    /// </summary>
    /// <param name="exception">The exception to be thrown.</param>
    /// <returns>A tuple containing the status code and response body.</returns>
    private static async Task<(int StatusCode, string Body)> ExecuteAsync(Exception exception)
    {
        var context = CreateContext();
        var middleware = CreateMiddleware(_ => throw exception);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync();
        return (context.Response.StatusCode, body);
    }

    // ─────────────────────────────────────────────────────────────────────
    // Exception type → HTTP status code mappings
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 400 status code when a ServiceRegistrationException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithServiceRegistrationException_Returns400()
    {
        var (status, body) = await ExecuteAsync(new ServiceRegistrationException("Registration failed"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Should().Contain("Service Registration Failed");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 500 status code when a StreamingException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithStreamingException_Returns500()
    {
        var (status, body) = await ExecuteAsync(new StreamingException("Stream broken"));

        status.Should().Be(StatusCodes.Status500InternalServerError);
        body.Should().Contain("Streaming Operation Failed");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 400 status code when a ProtocolException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithProtocolException_Returns400()
    {
        var (status, body) = await ExecuteAsync(new ProtocolException("Bad protocol"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Should().Contain("Protocol Translation Failed");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 500 status code when a GrpcWebBridgeException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithGrpcWebBridgeException_Returns500()
    {
        var (status, body) = await ExecuteAsync(new GrpcWebBridgeException("Bridge error"));

        status.Should().Be(StatusCodes.Status500InternalServerError);
        body.Should().Contain("Bridge Operation Failed");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 400 status code when an ArgumentNullException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithArgumentNullException_Returns400()
    {
        var (status, body) = await ExecuteAsync(new ArgumentNullException("myParam"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Should().Contain("Invalid Request");
        body.Should().Contain("myParam");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 400 status code when an ArgumentException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithArgumentException_Returns400()
    {
        var (status, body) = await ExecuteAsync(new ArgumentException("Bad argument"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Should().Contain("Invalid Argument");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 401 status code when an UnauthorizedAccessException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithUnauthorizedAccessException_Returns401()
    {
        var (status, body) = await ExecuteAsync(new UnauthorizedAccessException());

        status.Should().Be(StatusCodes.Status401Unauthorized);
        body.Should().Contain("Unauthorized");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 504 status code when a TimeoutException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithTimeoutException_Returns504()
    {
        var (status, body) = await ExecuteAsync(new TimeoutException("Timed out"));

        status.Should().Be(StatusCodes.Status504GatewayTimeout);
        body.Should().Contain("Operation Timeout");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 400 status code when an OperationCanceledException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithOperationCanceledException_Returns400()
    {
        var (status, body) = await ExecuteAsync(new OperationCanceledException("Cancelled"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Should().Contain("Operation Cancelled");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 400 status code when a ConfigurationException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithConfigurationException_Returns400()
    {
        var (status, body) = await ExecuteAsync(new ConfigurationException("Config key error"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Should().Contain("Configuration Error");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 400 status code when a ConfigurationException with key and value is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithConfigurationExceptionWithKey_Returns400()
    {
        var (status, body) = await ExecuteAsync(new ConfigurationException("testKey", "testValue", "Invalid configuration"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Should().Contain("Configuration Error");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 400 status code when a ValidationException is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithValidationException_Returns400()
    {
        var (status, body) = await ExecuteAsync(new ValidationException("Field is required"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Should().Contain("Validation Failed");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 400 status code when a ValidationException with field details is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithValidationExceptionWithField_Returns400()
    {
        var (status, body) = await ExecuteAsync(new ValidationException("email", "invalid-email", "email", "Email format is invalid"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.Should().Contain("Validation Failed");
        body.Should().Contain("email");
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns a 500 status code with an internal server error message when an unknown exception is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WithUnknownException_Returns500WithInternalServerError()
    {
        var (status, body) = await ExecuteAsync(new InvalidProgramException("Unknown error"));

        status.Should().Be(StatusCodes.Status500InternalServerError);
        body.Should().Contain("Internal Server Error");
    }

    // ─────────────────────────────────────────────────────────────────────
    // Response structure
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns an error response with the expected JSON fields.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_ErrorResponse_ContainsExpectedJsonFields()
    {
        var context = CreateContext();
        var middleware = CreateMiddleware(_ => throw new ArgumentException("test arg error"));

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8);
        var json = await reader.ReadToEndAsync();

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        root.TryGetProperty("success", out var success).Should().BeTrue();
        success.GetBoolean().Should().BeFalse();
        root.TryGetProperty("error", out _).Should().BeTrue();
        root.TryGetProperty("message", out _).Should().BeTrue();
        root.TryGetProperty("timestamp", out _).Should().BeTrue();
        root.TryGetProperty("path", out _).Should().BeTrue();
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class calls the next middleware in the pipeline when no exception is thrown.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WhenNoException_CallsNextAndDoesNotModifyResponse()
    {
        bool nextCalled = false;
        var context = CreateContext();
        var middleware = CreateMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class sets the content type to JSON.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_SetsContentTypeToJson()
    {
        var context = CreateContext();
        var middleware = CreateMiddleware(_ => throw new Exception("test"));

        await middleware.InvokeAsync(context);

        context.Response.ContentType.Should().Contain("application/json");
    }

    // ─────────────────────────────────────────────────────────────────────
    // Response already started / client abort
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Response feature that reports the response as already started, as happens after the first flush.
    /// </summary>
    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = StatusCodes.Status200OK;

        public string? ReasonPhrase { get; set; }

        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        public Stream Body { get; set; } = new MemoryStream();

        public bool HasStarted => true;

        public void OnStarting(Func<object, Task> callback, object state)
        {
        }

        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }
    }

    /// <summary>
    /// Creates a DefaultHttpContext whose response is backed by the given response feature.
    /// </summary>
    /// <param name="responseFeature">The response feature to install before the response is accessed.</param>
    /// <returns>A new instance of the DefaultHttpContext class.</returns>
    private static DefaultHttpContext CreateContextWithResponseFeature(IHttpResponseFeature responseFeature)
    {
        var features = new FeatureCollection();
        features.Set<IHttpRequestFeature>(new HttpRequestFeature());
        features.Set<IHttpResponseFeature>(responseFeature);

        var context = new DefaultHttpContext(features);
        context.Request.Path = "/grpc/test";
        context.TraceIdentifier = "trace-123";
        return context;
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class rethrows without writing an error body when the response has already started.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WhenResponseAlreadyStarted_RethrowsWithoutWritingBody()
    {
        var feature = new StartedResponseFeature();
        var context = CreateContextWithResponseFeature(feature);
        var middleware = CreateMiddleware(_ => throw new InvalidOperationException("Stream failed mid-flight"));

        var act = () => middleware.InvokeAsync(context);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Stream failed mid-flight");
        feature.Body.Length.Should().Be(0);
        feature.StatusCode.Should().Be(StatusCodes.Status200OK);
        context.Response.ContentType.Should().BeNull();
    }

    /// <summary>
    /// Tests that the ErrorHandlingMiddleware class returns without writing a response when the client aborted the request.
    /// </summary>
    [Fact]
    public async Task InvokeAsync_WhenClientAborted_ReturnsWithoutWritingResponse()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var context = CreateContext();
        context.RequestAborted = cts.Token;
        var middleware = CreateMiddleware(_ => throw new OperationCanceledException(cts.Token));

        await middleware.InvokeAsync(context);

        context.Response.ContentType.Should().BeNull();
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        context.Response.Body.Length.Should().Be(0);
    }
}
