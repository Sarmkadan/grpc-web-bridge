#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// Unit tests for WebhookPublisher routing, subscription management and statistics
// =====================================================================

using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GrpcWebBridge.Events;
using GrpcWebBridge.Integration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GrpcWebBridge.Tests;

public sealed class WebhookPublisherTests
{
    private static readonly Uri UrlA = new("https://hooks.test/a");
    private static readonly Uri UrlB = new("https://hooks.test/b");
    private static readonly Uri UrlC = new("https://hooks.test/c");
    private static readonly Uri BlockerUrl = new("https://hooks.test/blocker");
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task PublishEventAsync_RoutesOnlyToSubscriptionsListingTheEventType()
    {
        var handler = new RecordingHandler();
        using var factory = CreateFactory(handler);
        using var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);
        publisher.Subscribe(UrlA.ToString(), ["TestEvent"]);
        publisher.Subscribe(UrlB.ToString(), ["OtherEvent"]);

        await publisher.PublishEventAsync(new TestEvent());
        await publisher.PublishEventAsync(new OtherEvent());

        await WaitUntilAsync(() => handler.RequestUris.Length == 2);
        handler.RequestUris.Should().Equal(UrlA, UrlB);
    }

    [Fact]
    public async Task PublishEventAsync_EmptyEventTypes_ReceivesEveryEvent()
    {
        var handler = new RecordingHandler();
        using var factory = CreateFactory(handler);
        using var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);
        publisher.Subscribe(UrlA.ToString(), []);

        await publisher.PublishEventAsync(new TestEvent());
        await publisher.PublishEventAsync(new OtherEvent());

        await WaitUntilAsync(() => handler.RequestUris.Length == 2);
        handler.RequestUris.Should().Equal(UrlA, UrlA);
    }

    [Fact]
    public async Task PublishEventAsync_InactiveSubscription_IsSkipped()
    {
        var handler = new RecordingHandler();
        using var factory = CreateFactory(handler);
        using var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);
        publisher.Subscribe(UrlA.ToString(), ["TestEvent"]);
        var inactiveId = publisher.Subscribe(UrlB.ToString(), ["TestEvent"]);
        publisher.Subscribe(UrlC.ToString(), ["OtherEvent"]);
        publisher.GetSubscriptions().Single(s => s.Id == inactiveId).IsActive = false;

        // Events are processed in queue order, so the OtherEvent delivery to C
        // can only be observed after anything queued for B would have been sent.
        await publisher.PublishEventAsync(new TestEvent());
        await publisher.PublishEventAsync(new OtherEvent());

        await WaitUntilAsync(() => handler.RequestUris.Length == 2);
        handler.RequestUris.Should().Equal(UrlA, UrlC);
    }

    [Fact]
    public void GetSubscriptions_ExcludesInactiveSubscriptions()
    {
        var handler = new RecordingHandler();
        using var factory = CreateFactory(handler);
        using var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);
        var activeId = publisher.Subscribe(UrlA.ToString(), []);
        var inactiveId = publisher.Subscribe(UrlB.ToString(), []);
        publisher.GetSubscriptions().Single(s => s.Id == inactiveId).IsActive = false;

        var subscriptions = publisher.GetSubscriptions();

        subscriptions.Select(s => s.Id).Should().Equal(activeId);
    }

    [Fact]
    public void Unsubscribe_ExistingSubscription_ReturnsTrueOnceThenFalse()
    {
        var handler = new RecordingHandler();
        using var factory = CreateFactory(handler);
        using var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);
        var id = publisher.Subscribe(UrlA.ToString(), []);

        publisher.Unsubscribe(id).Should().BeTrue();
        publisher.Unsubscribe(id).Should().BeFalse();
        publisher.GetSubscriptions().Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessQueue_EventQueuedForRemovedSubscription_IsDroppedWithoutDelivery()
    {
        var blockerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseBlocker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new RecordingHandler(async (uri, cancellationToken) =>
        {
            if (uri == BlockerUrl)
            {
                blockerStarted.TrySetResult();
                await releaseBlocker.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            return HttpStatusCode.OK;
        });
        using var factory = CreateFactory(handler);
        using var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);
        publisher.Subscribe(BlockerUrl.ToString(), ["BlockEvent"]);
        var removedId = publisher.Subscribe(UrlB.ToString(), ["TestEvent"]);

        // Hold the processing loop on the first event so the next one stays queued.
        await publisher.PublishEventAsync(new BlockEvent());
        await blockerStarted.Task.WaitAsync(WaitTimeout);

        await publisher.PublishEventAsync(new TestEvent());
        publisher.Unsubscribe(removedId).Should().BeTrue();

        releaseBlocker.TrySetResult();

        // FIFO queue: once the second BlockEvent is delivered, the queued TestEvent has been processed.
        await publisher.PublishEventAsync(new BlockEvent());
        await WaitUntilAsync(() => handler.RequestUris.Count(u => u == BlockerUrl) == 2);
        handler.RequestUris.Should().Equal(BlockerUrl, BlockerUrl);
    }

    [Fact]
    public void GetStatistics_NoSubscriptions_ReturnsZeroes()
    {
        var handler = new RecordingHandler();
        using var factory = CreateFactory(handler);
        using var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);

        var statistics = JsonSerializer.SerializeToElement(publisher.GetStatistics());

        statistics.GetProperty("totalSubscriptions").GetInt64().Should().Be(0);
        statistics.GetProperty("activeSubscriptions").GetInt64().Should().Be(0);
        statistics.GetProperty("totalEventsSent").GetInt64().Should().Be(0);
        statistics.GetProperty("totalEventsFailed").GetInt64().Should().Be(0);
        statistics.GetProperty("averageFailureRate").GetDouble().Should().Be(0);
    }

    [Fact]
    public void GetStatistics_AverageFailureRate_IsMeanOfPerSubscriptionRatiosRoundedToTwoDecimals()
    {
        var handler = new RecordingHandler();
        using var factory = CreateFactory(handler);
        using var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);
        var failedOnlyId = publisher.Subscribe(UrlA.ToString(), []);
        var mixedId = publisher.Subscribe(UrlB.ToString(), []);
        publisher.Subscribe(UrlC.ToString(), []);

        // Ratios: 1/(0+1+1) = 0.5, 1/(1+1+1) = 0.3333, 0/(0+0+1) = 0. Mean = 0.2778 -> 0.28.
        var subscriptions = publisher.GetSubscriptions();
        subscriptions.Single(s => s.Id == failedOnlyId).FailureCount = 1;
        var mixed = subscriptions.Single(s => s.Id == mixedId);
        mixed.SuccessCount = 1;
        mixed.FailureCount = 1;

        var statistics = JsonSerializer.SerializeToElement(publisher.GetStatistics());

        statistics.GetProperty("totalSubscriptions").GetInt64().Should().Be(3);
        statistics.GetProperty("activeSubscriptions").GetInt64().Should().Be(3);
        statistics.GetProperty("totalEventsSent").GetInt64().Should().Be(1);
        statistics.GetProperty("totalEventsFailed").GetInt64().Should().Be(2);
        statistics.GetProperty("averageFailureRate").GetDouble().Should().BeApproximately(0.28, 1e-9);
    }

    [Fact]
    public async Task PublishEventAsync_NullEvent_ThrowsArgumentNullException()
    {
        var handler = new RecordingHandler();
        using var factory = CreateFactory(handler);
        using var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);

        Func<Task> act = () => publisher.PublishEventAsync(null!);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task Dispose_WithBlockedDelivery_CompletesWithinFiveSeconds()
    {
        var requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new RecordingHandler(async (_, cancellationToken) =>
        {
            requestStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            return HttpStatusCode.OK;
        });
        using var factory = CreateFactory(handler);
        var publisher = new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory);
        publisher.Subscribe(UrlA.ToString(), []);
        await publisher.PublishEventAsync(new TestEvent());
        await requestStarted.Task.WaitAsync(WaitTimeout);

        var stopwatch = Stopwatch.StartNew();
        publisher.Dispose();
        stopwatch.Stop();

        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    private static HttpClientFactory CreateFactory(HttpMessageHandler handler)
    {
        var factory = new HttpClientFactory(NullLogger<HttpClientFactory>.Instance);
        factory.RegisterClient("webhook", new HttpClient(handler));
        return factory;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + WaitTimeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition was not met within the wait timeout.");
            }

            await Task.Delay(10).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Records the URI of every outgoing webhook request, in the order the handler received them.
    /// </summary>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly ConcurrentQueue<Uri> _requestUris = new();
        private readonly Func<Uri, CancellationToken, Task<HttpStatusCode>>? _respond;

        public RecordingHandler(Func<Uri, CancellationToken, Task<HttpStatusCode>>? respond = null)
        {
            _respond = respond;
        }

        public Uri[] RequestUris => _requestUris.ToArray();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            _requestUris.Enqueue(uri);

            var status = _respond is null
                ? HttpStatusCode.OK
                : await _respond(uri, cancellationToken).ConfigureAwait(false);

            return new HttpResponseMessage(status);
        }
    }

    private sealed class TestEvent : EventBase
    {
    }

    private sealed class OtherEvent : EventBase
    {
    }

    private sealed class BlockEvent : EventBase
    {
    }
}
