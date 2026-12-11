#nullable enable
using System.Reflection;
using FluentAssertions;
using GrpcWebBridge.Domain;
using GrpcWebBridge.Domain.Models;
using GrpcWebBridge.Streaming;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GrpcWebBridge.Tests;

/// <summary>
/// Tests for the internal <c>FlowControlledStream</c>. The stream is created through
/// <see cref="BidirectionalStreamingEngine.OpenStreamAsync"/>, the same factory production code
/// uses. The channel pair is read through the stream's private <c>_context</c> field because
/// the production assembly does not expose internals to the test project.
/// </summary>
public sealed class FlowControlledStreamTests
{
    private static BidirectionalStreamingEngine CreateEngine(FlowControlOptions? options = null) =>
        new(NullLoggerFactory.Instance, options, null, 100);

    private static FlowControlOptions WideOptions(int window = 64) => new()
    {
        Mode = FlowControlMode.CreditWindow,
        InitialWindowSize = window,
        MaxWindowSize = window,
        InboundChannelCapacity = 16,
        OutboundChannelCapacity = 16,
        MaxProducerWaitTime = null
    };

    private static BidirectionalStreamContext ContextOf(IFlowControlledStream stream)
    {
        FieldInfo field = stream.GetType().GetField("_context", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("FlowControlledStream._context not found.");
        return (BidirectionalStreamContext)field.GetValue(stream)!;
    }

    private static StreamMessage Msg(string id, int seq) =>
        new(id, seq, new byte[] { (byte)seq });

    [Fact]
    public async Task WriteAsync_MultipleMessages_EnqueuedOnOutboundChannelInOrder()
    {
        await using var engine = CreateEngine(WideOptions());
        var stream = await engine.OpenStreamAsync("ordered", MethodType.BidirectionalStreaming);

        for (int seq = 1; seq <= 5; seq++)
        {
            await stream.WriteAsync(Msg("ordered", seq));
        }

        var reader = ContextOf(stream).OutboundChannel.Reader;
        var received = new List<int>();
        while (reader.TryRead(out var message))
        {
            received.Add(message.SequenceNumber);
        }

        received.Should().Equal(1, 2, 3, 4, 5);
    }

    [Fact]
    public async Task WriteAsync_AfterDisposeAsync_ThrowsObjectDisposedException()
    {
        // Not disposed: BidirectionalStreamingEngine.DisposeAsync would re-abort the already-disposed stream.
        var engine = CreateEngine(WideOptions());
        var stream = await engine.OpenStreamAsync("disposed-write", MethodType.BidirectionalStreaming);
        await stream.DisposeAsync();

        Func<Task> act = async () => await stream.WriteAsync(Msg("disposed-write", 1)).AsTask();

        await act.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task CompleteWritingAsync_CompletesOutboundReader_EnumerationEnds()
    {
        await using var engine = CreateEngine(WideOptions());
        var stream = await engine.OpenStreamAsync("complete", MethodType.ServerStreaming);
        await stream.WriteAsync(Msg("complete", 1));
        await stream.WriteAsync(Msg("complete", 2));

        await stream.CompleteWritingAsync();

        var reader = ContextOf(stream).OutboundChannel.Reader;
        var received = new List<int>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await foreach (var message in reader.ReadAllAsync(cts.Token))
        {
            received.Add(message.SequenceNumber);
        }

        received.Should().Equal(1, 2);
        reader.Completion.IsCompleted.Should().BeTrue();
        stream.State.Should().Be(StreamState.HalfClosed);
    }

    [Fact]
    public async Task AbortAsync_FaultsInboundAndOutboundChannels_ReadersObserveException()
    {
        await using var engine = CreateEngine(WideOptions());
        var stream = await engine.OpenStreamAsync("aborted", MethodType.BidirectionalStreaming);
        var context = ContextOf(stream);

        await stream.AbortAsync(GrpcStatusCode.Unavailable, "upstream gone");

        Func<Task> outboundRead = () => context.OutboundChannel.Reader.ReadAsync().AsTask();
        await outboundRead.Should().ThrowAsync<OperationCanceledException>();

        Func<Task> inboundRead = async () =>
        {
            await foreach (var _ in stream.ReadAllAsync())
            {
            }
        };
        await inboundRead.Should().ThrowAsync<OperationCanceledException>();

        context.FinalStatus.Should().Be(GrpcStatusCode.Unavailable);
        context.CloseReason.Should().Be("upstream gone");
        stream.State.Should().Be(StreamState.Failed);
    }

    [Fact]
    public async Task ReadAllAsync_CancellationRequested_ThrowsOperationCanceledException()
    {
        await using var engine = CreateEngine(WideOptions());
        var stream = await engine.OpenStreamAsync("cancel-read", MethodType.BidirectionalStreaming);

        using var cts = new CancellationTokenSource();
        Func<Task> act = async () =>
        {
            await foreach (var _ in stream.ReadAllAsync(cts.Token))
            {
            }
        };

        var pending = act();
        await Task.Delay(30);
        cts.Cancel();

        Func<Task> observed = () => pending.WaitAsync(TimeSpan.FromSeconds(5));
        await observed.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_SecondCallIsNoOp_AndContextIsDisposed()
    {
        // Not disposed: BidirectionalStreamingEngine.DisposeAsync would re-abort the already-disposed stream.
        var engine = CreateEngine(WideOptions());
        var stream = await engine.OpenStreamAsync("dispose-twice", MethodType.BidirectionalStreaming);
        var context = ContextOf(stream);

        await stream.DisposeAsync();

        context.LifetimeCts.IsCancellationRequested.Should().BeTrue();
        context.OutboundChannel.Reader.Completion.IsCompleted.Should().BeTrue();
        context.InboundChannel.Reader.Completion.IsCompleted.Should().BeTrue();

        Func<Task> secondDispose = async () => await stream.DisposeAsync().AsTask();
        await secondDispose.Should().NotThrowAsync();
    }

    [Fact]
    public async Task WriteAsync_BlockedByBackpressure_UnblocksWhenTokenCancelled()
    {
        await using var engine = CreateEngine(WideOptions(window: 1));
        var stream = await engine.OpenStreamAsync("blocked", MethodType.BidirectionalStreaming);

        await stream.WriteAsync(Msg("blocked", 1));

        using var cts = new CancellationTokenSource();
        Func<Task> blockedWrite = async () => await stream.WriteAsync(Msg("blocked", 2), cts.Token).AsTask();
        var pending = blockedWrite();

        await Task.Delay(60);
        pending.IsCompleted.Should().BeFalse("the credit window is exhausted, so the write must wait");

        cts.Cancel();

        Func<Task> observed = () => pending.WaitAsync(TimeSpan.FromSeconds(5));
        await observed.Should().ThrowAsync<OperationCanceledException>();
        ContextOf(stream).OutboundChannel.Reader.Count.Should().Be(1);
    }
}
