#nullable enable

// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// ====================================================================

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using GrpcWebBridge.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

/// <summary>
/// Tests for the HealthCheckResponseWriter class.
/// </summary>
public sealed class HealthCheckResponseWriterTests
{
    /// <summary>
    /// Tests that a Healthy report is written with HTTP 200.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_HealthyReport_Returns200()
    {
        // Arrange
        var context = CreateContext();
        var report = CreateReport(
            ("db", HealthStatus.Healthy, null, null));

        // Act
        await HealthCheckResponseWriter.WriteHealthCheckResponse(context, report);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Tests that a Degraded report is written with HTTP 200 so Kubernetes keeps the pod ready.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_DegradedReport_Returns200()
    {
        // Arrange
        var context = CreateContext();
        var report = CreateReport(
            ("cache", HealthStatus.Degraded, "slow", null));

        // Act
        await HealthCheckResponseWriter.WriteHealthCheckResponse(context, report);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>
    /// Tests that an Unhealthy report is written with HTTP 503.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_UnhealthyReport_Returns503()
    {
        // Arrange
        var context = CreateContext();
        var report = CreateReport(
            ("db", HealthStatus.Unhealthy, "down", null));

        // Act
        await HealthCheckResponseWriter.WriteHealthCheckResponse(context, report);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>
    /// Tests that the response content type is application/json.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_AnyReport_SetsJsonContentType()
    {
        // Arrange
        var context = CreateContext();
        var report = CreateReport(
            ("db", HealthStatus.Healthy, null, null));

        // Act
        await HealthCheckResponseWriter.WriteHealthCheckResponse(context, report);

        // Assert
        context.Response.ContentType.Should().Be("application/json");
    }

    /// <summary>
    /// Tests that the top-level body uses camelCase names, a lowercase status string and a duration in seconds.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_Body_ContainsCamelCaseTopLevelFields()
    {
        // Arrange
        var context = CreateContext();
        var report = CreateReport(
            ("db", HealthStatus.Degraded, null, null));

        // Act
        await HealthCheckResponseWriter.WriteHealthCheckResponse(context, report);
        using var document = ReadBody(context);
        var root = document.RootElement;

        // Assert
        root.GetProperty("status").GetString().Should().Be("degraded");
        root.GetProperty("totalDuration").GetDouble().Should().BeApproximately(report.TotalDuration.TotalSeconds, 0.001);
        root.TryGetProperty("timestamp", out _).Should().BeTrue();
        root.TryGetProperty("Status", out _).Should().BeFalse();
    }

    /// <summary>
    /// Tests that checks are keyed by entry name and each entry exposes status, description, duration and exception.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_Body_ChecksKeyedByEntryNameWithExpectedFields()
    {
        // Arrange
        var context = CreateContext();
        var report = CreateReport(
            ("db", HealthStatus.Healthy, "connected", null));

        // Act
        await HealthCheckResponseWriter.WriteHealthCheckResponse(context, report);
        using var document = ReadBody(context);
        var entry = document.RootElement.GetProperty("checks").GetProperty("db");

        // Assert
        entry.GetProperty("status").GetString().Should().Be("healthy");
        entry.GetProperty("description").GetString().Should().Be("connected");
        entry.GetProperty("duration").GetDouble().Should().BeGreaterThanOrEqualTo(0);
        entry.TryGetProperty("exception", out var exception).Should().BeTrue();
        exception.ValueKind.Should().Be(JsonValueKind.Null);
        entry.EnumerateObject().Select(p => p.Name).Should()
            .BeEquivalentTo(new[] { "status", "description", "duration", "exception" });
    }

    /// <summary>
    /// Tests that an entry carrying an exception exposes only the exception message, not its stack trace.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_EntryWithException_ExposesOnlyMessage()
    {
        // Arrange
        var context = CreateContext();
        var exception = CreateExceptionWithStackTrace("connection refused");
        var report = CreateReport(
            ("db", HealthStatus.Unhealthy, "failed", exception));

        // Act
        await HealthCheckResponseWriter.WriteHealthCheckResponse(context, report);
        using var document = ReadBody(context);
        var entry = document.RootElement.GetProperty("checks").GetProperty("db");

        // Assert
        entry.GetProperty("exception").ValueKind.Should().Be(JsonValueKind.String);
        entry.GetProperty("exception").GetString().Should().Be("connection refused");
        entry.EnumerateObject().Select(p => p.Name).Should().NotContain("stackTrace");
        entry.EnumerateObject().Select(p => p.Name).Should().NotContain("stackTraceString");
        entry.GetProperty("status").GetString().Should().Be("unhealthy");
    }

    /// <summary>
    /// Tests that a report with no entries serialises checks as an empty object.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_EmptyReport_SerialisesChecksAsEmptyObject()
    {
        // Arrange
        var context = CreateContext();
        var report = CreateReport();

        // Act
        await HealthCheckResponseWriter.WriteHealthCheckResponse(context, report);
        using var document = ReadBody(context);
        var checks = document.RootElement.GetProperty("checks");

        // Assert
        checks.ValueKind.Should().Be(JsonValueKind.Object);
        checks.EnumerateObject().Any().Should().BeFalse();
        document.RootElement.GetProperty("status").GetString().Should().Be("healthy");
    }

    /// <summary>
    /// Tests that a null HTTP context throws ArgumentNullException.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_NullContext_ThrowsArgumentNullException()
    {
        // Arrange
        var report = CreateReport();

        // Act
        Func<Task> act = () => HealthCheckResponseWriter.WriteHealthCheckResponse(null!, report);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    /// <summary>
    /// Tests that a null health report throws ArgumentNullException.
    /// </summary>
    [Fact]
    public async Task WriteHealthCheckResponse_NullReport_ThrowsArgumentNullException()
    {
        // Arrange
        var context = CreateContext();

        // Act
        Func<Task> act = () => HealthCheckResponseWriter.WriteHealthCheckResponse(context, null!);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static HealthReport CreateReport(
        params (string Name, HealthStatus Status, string? Description, Exception? Exception)[] entries)
    {
        var dictionary = new Dictionary<string, HealthReportEntry>();
        foreach (var (name, status, description, exception) in entries)
        {
            dictionary[name] = new HealthReportEntry(
                status,
                description,
                TimeSpan.FromMilliseconds(15),
                exception,
                null);
        }

        return new HealthReport(dictionary, TimeSpan.FromMilliseconds(250));
    }

    private static Exception CreateExceptionWithStackTrace(string message)
    {
        try
        {
            throw new InvalidOperationException(message);
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }
    }

    private static JsonDocument ReadBody(DefaultHttpContext context)
    {
        var body = (MemoryStream)context.Response.Body;
        body.Position = 0;
        return JsonDocument.Parse(Encoding.UTF8.GetString(body.ToArray()));
    }
}
