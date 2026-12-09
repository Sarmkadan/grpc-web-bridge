#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =============================================================================

using System.Diagnostics;
using FluentAssertions;
using GrpcWebBridge.Domain;
using GrpcWebBridge.Streaming;
using GrpcWebBridge.Telemetry;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace GrpcWebBridge.Tests;

/// <summary>
/// Tests for the per-stream <see cref="Activity"/> spans and Trace-level frame logging
/// added to <see cref="StreamAdapter"/>.
/// </summary>
public sealed class StreamAdapterTelemetryTests : IDisposable
{
    private readonly TraceCapturingLogger _logger = new();
    private readonly StreamAdapter _sut;
    private readonly ActivityListener _listener;

    public StreamAdapterTelemetryTests()
    {
        _sut = new StreamAdapter(_logger, Substitute.For<IStreamingSessionManager>());
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == BridgeActivitySource.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose()
    {
        _listener.Dispose();
        _sut.Dispose();
    }

    [Fact]
    public void StartStreamActivity_WithListener_CreatesServerSpanNamedGrpcStreamWithStreamIdTag()
    {
        // Act
        using var activity = _sut.StartStreamActivity("stream-42");

        // Assert
        activity.Should().NotBeNull();
        activity!.OperationName.Should().Be(BridgeActivitySource.GrpcStream);
        activity.Kind.Should().Be(ActivityKind.Server);
        activity.Source.Name.Should().Be(BridgeActivitySource.Name);
        activity.GetTagItem(BridgeActivitySource.TagStreamId).Should().Be("stream-42");
    }

    [Fact]
    public void StartStreamActivity_EachCall_CreatesDistinctSpan()
    {
        // Act
        using var first = _sut.StartStreamActivity("stream-1");
        using var second = _sut.StartStreamActivity("stream-2");

        // Assert
        first.Should().NotBeNull();
        second.Should().NotBeNull();
        first!.Id.Should().NotBe(second!.Id);
        second.GetTagItem(BridgeActivitySource.TagStreamId).Should().Be("stream-2");
    }

    [Fact]
    public void StartStreamActivity_EmptyStreamId_ThrowsArgumentException()
    {
        // Act
        var action = () => _sut.StartStreamActivity(string.Empty);

        // Assert
        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void StartStreamActivity_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        _sut.Dispose();

        // Act
        var action = () => _sut.StartStreamActivity("stream-1");

        // Assert
        action.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void FrameMessage_WithStreamSpan_RecordsDataFrameEvent()
    {
        // Arrange
        using var activity = _sut.StartStreamActivity("stream-1");

        // Act
        _sut.FrameMessage(new byte[] { 1, 2, 3 }, activity);

        // Assert
        var frameEvent = activity!.Events.Should().ContainSingle().Subject;
        frameEvent.Name.Should().Be(BridgeActivitySource.FrameEvent);
        var tags = frameEvent.Tags.ToDictionary(t => t.Key, t => t.Value);
        tags[BridgeActivitySource.TagFrameType].Should().Be("data");
        tags[BridgeActivitySource.TagFrameLength].Should().Be(3);
        tags[BridgeActivitySource.TagFrameCompressed].Should().Be(false);
    }

    [Fact]
    public async Task DeframeMessageAsync_WithStreamSpan_RecordsDataFrameEvent()
    {
        // Arrange
        using var activity = _sut.StartStreamActivity("stream-1");
        var framed = _sut.FrameMessage(new byte[] { 9, 8 });
        using var ms = new MemoryStream(framed);

        // Act
        var payload = await _sut.DeframeMessageAsync(ms, CancellationToken.None, activity);

        // Assert
        payload.Should().Equal(9, 8);
        var tags = activity!.Events.Should().ContainSingle().Subject.Tags.ToDictionary(t => t.Key, t => t.Value);
        tags[BridgeActivitySource.TagFrameType].Should().Be("data");
        tags[BridgeActivitySource.TagFrameLength].Should().Be(2);
    }

    [Fact]
    public async Task DeframeMessageAsync_TrailerWithStreamSpan_RecordsTrailerFrameEvent()
    {
        // Arrange
        using var activity = _sut.StartStreamActivity("stream-1");
        var trailer = _sut.CreateTrailerFrame(GrpcStatusCode.Ok, null);
        using var ms = new MemoryStream(trailer);

        // Act
        var payload = await _sut.DeframeMessageAsync(ms, CancellationToken.None, activity);

        // Assert
        payload.Should().BeNull();
        var tags = activity!.Events.Should().ContainSingle().Subject.Tags.ToDictionary(t => t.Key, t => t.Value);
        tags[BridgeActivitySource.TagFrameType].Should().Be("trailer");
        tags[BridgeActivitySource.TagFrameLength].Should().Be(trailer.Length - 5);
    }

    [Fact]
    public async Task DeframeMessageAsync_CompressedFlagSet_RecordsCompressedTrue()
    {
        // Arrange: compressed-flag header (0x01) with a 2-byte body
        using var activity = _sut.StartStreamActivity("stream-1");
        using var ms = new MemoryStream(new byte[] { 0x01, 0x00, 0x00, 0x00, 0x02, 0xAA, 0xBB });

        // Act
        await _sut.DeframeMessageAsync(ms, CancellationToken.None, activity);

        // Assert
        var tags = activity!.Events.Should().ContainSingle().Subject.Tags.ToDictionary(t => t.Key, t => t.Value);
        tags[BridgeActivitySource.TagFrameCompressed].Should().Be(true);
    }

    [Fact]
    public void FrameMessage_WithoutStreamSpan_ProducesSameBytesAsWithSpan()
    {
        // Arrange
        var payload = new byte[] { 0x10, 0x20, 0x30 };
        using var activity = _sut.StartStreamActivity("stream-1");

        // Act
        var withoutSpan = _sut.FrameMessage(payload);
        var withSpan = _sut.FrameMessage(payload, activity);

        // Assert
        withSpan.Should().Equal(withoutSpan);
    }

    [Fact]
    public void FrameMessage_TraceEnabled_LogsOneTraceLinePerFrame()
    {
        // Arrange
        _logger.Enabled = true;

        // Act
        _sut.FrameMessage(new byte[] { 1 });

        // Assert
        _logger.TraceCount.Should().Be(1);
    }

    [Fact]
    public async Task DeframeMessageAsync_TraceEnabled_LogsTraceForDataAndTrailer()
    {
        // Arrange: build fixture bytes with Trace disabled so only the deframe calls are counted
        var bytes = _sut.FrameMessage(new byte[] { 1 })
            .Concat(_sut.CreateTrailerFrame(GrpcStatusCode.Ok, null))
            .ToArray();
        using var ms = new MemoryStream(bytes);
        _logger.Enabled = true;

        // Act
        await _sut.DeframeMessageAsync(ms);
        await _sut.DeframeMessageAsync(ms);

        // Assert
        _logger.TraceCount.Should().Be(2);
    }

    [Fact]
    public void FrameMessage_TraceDisabled_EmitsNoTraceLines()
    {
        // Arrange
        _logger.Enabled = false;

        // Act
        _sut.FrameMessage(new byte[] { 1 });

        // Assert
        _logger.TraceCount.Should().Be(0);
    }

    /// <summary>
    /// Minimal <see cref="ILogger{T}"/> that records Trace-level writes and reports Trace as enabled
    /// only when <see cref="Enabled"/> is set, so tests can observe both guarded paths.
    /// </summary>
    private sealed class TraceCapturingLogger : ILogger<StreamAdapter>
    {
        public bool Enabled { get; set; }
        public int TraceCount { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => Enabled && logLevel == LogLevel.Trace;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Trace && Enabled)
            {
                TraceCount++;
            }
        }
    }
}
