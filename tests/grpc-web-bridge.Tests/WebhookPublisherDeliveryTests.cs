#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// Unit tests for WebhookPublisher delivery (disposal, cancellation, failure counting)
// =====================================================================

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GrpcWebBridge.Events;
using GrpcWebBridge.Integration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GrpcWebBridge.Tests;

public sealed class WebhookPublisherDeliveryTests
{
    private const string WebhookUrl = "https://hooks.test/events";

    [Fact]
    public async Task Delivery_OnSuccess_DisposesResponseAndCountsSuccessOnce()
    {
        var responseContent = new TrackingContent();
        var handler = new StubHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = responseContent }));

        using var factory = CreateFactory(handler);
        using var publisher = CreatePublisher(factory, new WebhookPublisherOptions());
        var id = publisher.Subscribe(WebhookUrl, []);

        await publisher.PublishEventAsync(new TestEvent());

        await WaitForAsync(() => responseContent.IsDisposed);
        var subscription = GetSubscription(publisher, id);
        subscription.SuccessCount.Should().Be(1);
        subscription.FailureCount.Should().Be(0);
        handler.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Delivery_ServerErrorThenSuccess_CountsNoFailure()
    {
        var attempts = 0;
        var handler = new StubHandler((_, _) =>
        {
            var status = Interlocked.Increment(ref attempts) == 1
                ? HttpStatusCode.InternalServerError
                : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(status));
        });

        using var factory = CreateFactory(handler);
        using var publisher = CreatePublisher(factory, new WebhookPublisherOptions { MaxRetries = 1 });
        var id = publisher.Subscribe(WebhookUrl, []);

        await publisher.PublishEventAsync(new TestEvent());

        await WaitForAsync(() => GetSubscription(publisher, id).SuccessCount == 1);
        handler.CallCount.Should().Be(2);
        GetSubscription(publisher, id).FailureCount.Should().Be(0);
    }

    [Fact]
    public async Task Delivery_AllAttemptsFail_CountsOneFailurePerEvent()
    {
        var handler = new StubHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        using var factory = CreateFactory(handler);
        using var publisher = CreatePublisher(factory, new WebhookPublisherOptions { MaxRetries = 1 });
        var id = publisher.Subscribe(WebhookUrl, []);

        await publisher.PublishEventAsync(new TestEvent());

        // One initial attempt plus one retry, but a single failed event.
        await WaitForAsync(() => handler.CallCount == 2);
        await WaitForAsync(() => GetSubscription(publisher, id).FailureCount == 1);
        GetSubscription(publisher, id).FailureCount.Should().Be(1);
        GetSubscription(publisher, id).SuccessCount.Should().Be(0);
    }

    [Fact]
    public async Task Dispose_WithInFlightRequest_CancelsRequestWithoutCountingFailure()
    {
        var requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requestCanceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new StubHandler(async (_, cancellationToken) =>
        {
            requestStarted.TrySetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                requestCanceled.TrySetResult();
                throw;
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        using var factory = CreateFactory(handler);
        var publisher = CreatePublisher(factory, new WebhookPublisherOptions());
        var id = publisher.Subscribe(WebhookUrl, []);

        await publisher.PublishEventAsync(new TestEvent());
        await requestStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        publisher.Dispose();

        await requestCanceled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var subscription = GetSubscription(publisher, id);
        subscription.FailureCount.Should().Be(0);
        subscription.SuccessCount.Should().Be(0);
    }

    private static HttpClientFactory CreateFactory(HttpMessageHandler handler)
    {
        var factory = new HttpClientFactory(NullLogger<HttpClientFactory>.Instance);
        factory.RegisterClient("webhook", new HttpClient(handler));
        return factory;
    }

    private static WebhookPublisher CreatePublisher(HttpClientFactory factory, WebhookPublisherOptions options)
    {
        return new WebhookPublisher(NullLogger<WebhookPublisher>.Instance, factory, options);
    }

    private static WebhookSubscription GetSubscription(WebhookPublisher publisher, string id)
    {
        return publisher.GetSubscriptions().Single(s => s.Id == id);
    }

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 10000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Webhook delivery condition was not met in time.");
            }

            await Task.Delay(10);
        }
    }

    private sealed class TestEvent : EventBase
    {
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;
        private int _callCount;

        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        {
            _respond = respond;
        }

        public int CallCount => Volatile.Read(ref _callCount);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            return _respond(request, cancellationToken);
        }
    }

    private sealed class TrackingContent : HttpContent
    {
        private volatile bool _disposed;

        public bool IsDisposed => _disposed;

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.CompletedTask;

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _disposed = true;
            }

            base.Dispose(disposing);
        }
    }
}
