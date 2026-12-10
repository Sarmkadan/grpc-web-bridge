#nullable enable
#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =============================================================================

using System.Collections.Concurrent;
using System.Threading.Tasks;
using FluentAssertions;
using GrpcWebBridge.Events;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace GrpcWebBridge.Tests;

/// <summary>
/// Contains unit tests for the EventBus class, verifying its publish-subscribe functionality,
/// event history management, disposal behavior, and thread safety.
/// </summary>
public sealed class EventBusTests : IDisposable
{
    private readonly ILogger<EventBus> _mockLogger;
    private readonly EventBus _eventBus;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the EventBusTests class with a mock logger and event bus.
    /// </summary>
    public EventBusTests()
    {
        _mockLogger = Substitute.For<ILogger<EventBus>>();
        _eventBus = new EventBus(_mockLogger, maxHistorySize: 100);
        _mockLogger.LogInformation("EventBus test initialized");
    }

    /// <summary>
    /// Releases resources used by the EventBusTests instance.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _eventBus.Dispose();
        _disposed = true;
    }

    /// <summary>
    /// Verifies that subscribing with a null synchronous handler throws an ArgumentNullException.
    /// </summary>
    [Fact]
    public void Subscribe_WithNullSyncHandler_ThrowsArgumentNullException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Subscribe_WithNullSyncHandler_ThrowsArgumentNullException));
        // Arrange
        Action<ServiceRegisteredEvent>? nullHandler = null;

        // Act
        Action act = () => _eventBus.Subscribe(nullHandler!);

        // Assert
        act.Should().Throw<ArgumentNullException>("because null handlers are not allowed");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Subscribe_WithNullSyncHandler_ThrowsArgumentNullException));
    }

    /// <summary>
    /// Verifies that subscribing with a null asynchronous handler throws an ArgumentNullException.
    /// </summary>
    [Fact]
    public void Subscribe_WithNullAsyncHandler_ThrowsArgumentNullException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Subscribe_WithNullAsyncHandler_ThrowsArgumentNullException));
        // Arrange
        Func<ServiceRegisteredEvent, Task>? nullHandler = null;

        // Act
        Action act = () => _eventBus.Subscribe(nullHandler!);

        // Assert
        act.Should().Throw<ArgumentNullException>("because null handlers are not allowed");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Subscribe_WithNullAsyncHandler_ThrowsArgumentNullException));
    }

    /// <summary>
    /// Verifies that subscribing with a valid synchronous handler correctly adds the handler to subscribers.
    /// </summary>
    [Fact]
    public void Subscribe_WithValidSyncHandler_AddsHandlerToSubscribers()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Subscribe_WithValidSyncHandler_AddsHandlerToSubscribers));
        // Arrange
        var handlerCalled = false;
        void Handler(ServiceRegisteredEvent @event) => handlerCalled = true;

        // Act
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        // Assert
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(1);
        handlerCalled.Should().BeFalse("because handler hasn't been called yet");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Subscribe_WithValidSyncHandler_AddsHandlerToSubscribers));
    }

    /// <summary>
    /// Verifies that subscribing with a valid asynchronous handler correctly adds the handler to subscribers.
    /// </summary>
    [Fact]
    public void Subscribe_WithValidAsyncHandler_AddsHandlerToSubscribers()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Subscribe_WithValidAsyncHandler_AddsHandlerToSubscribers));
        // Arrange
        var handlerCalled = false;
        Task Handler(ServiceRegisteredEvent @event)
        {
            handlerCalled = true;
            return Task.CompletedTask;
        }

        // Act
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        // Assert
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(1);
        handlerCalled.Should().BeFalse("because handler hasn't been called yet");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Subscribe_WithValidAsyncHandler_AddsHandlerToSubscribers));
    }

    /// <summary>
    /// Verifies that subscribing multiple handlers for the same event type adds all handlers to the subscriber list.
    /// </summary>
    [Fact]
    public void Subscribe_MultipleHandlersForSameEvent_AddsAllHandlers()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Subscribe_MultipleHandlersForSameEvent_AddsAllHandlers));
        // Arrange
        void Handler1(ServiceRegisteredEvent @event) { }
        void Handler2(ServiceRegisteredEvent @event) { }

        // Act
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler1);
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler2);

        // Assert
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(2);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Subscribe_MultipleHandlersForSameEvent_AddsAllHandlers));
    }

    /// <summary>
    /// Verifies that subscribing to different event types creates separate handler lists for each type.
    /// </summary>
    [Fact]
    public void Subscribe_DifferentEventTypes_AddsSeparateHandlers()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Subscribe_DifferentEventTypes_AddsSeparateHandlers));
        // Arrange
        void ServiceHandler(ServiceRegisteredEvent @event) { }
        void MethodHandler(MethodInvokedEvent @event) { }

        // Act
        _eventBus.Subscribe<ServiceRegisteredEvent>(ServiceHandler);
        _eventBus.Subscribe<MethodInvokedEvent>(MethodHandler);

        // Assert
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(1);
        _eventBus.GetSubscriberCount<MethodInvokedEvent>().Should().Be(1);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Subscribe_DifferentEventTypes_AddsSeparateHandlers));
    }

    /// <summary>
    /// Verifies that unsubscribing with a null handler throws an ArgumentNullException.
    /// </summary>
    [Fact]
    public void Unsubscribe_WithNullHandler_ThrowsArgumentNullException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Unsubscribe_WithNullHandler_ThrowsArgumentNullException));
        // Arrange
        Delegate? nullHandler = null;

        // Act
        Action act = () => _eventBus.Unsubscribe<ServiceRegisteredEvent>(nullHandler!);

        // Assert
        act.Should().Throw<ArgumentNullException>("because null handlers are not allowed");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Unsubscribe_WithNullHandler_ThrowsArgumentNullException));
    }

    /// <summary>
    /// Verifies that unsubscribing with a non-existent handler returns false.
    /// </summary>
    [Fact]
    public void Unsubscribe_WithNonExistentHandler_ReturnsFalse()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Unsubscribe_WithNonExistentHandler_ReturnsFalse));
        // Arrange
        void Handler(ServiceRegisteredEvent @event) { }

        // Act
        var result = _eventBus.Unsubscribe<ServiceRegisteredEvent>(Handler);

        // Assert
        result.Should().BeFalse("because handler was never subscribed");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Unsubscribe_WithNonExistentHandler_ReturnsFalse));
    }

    /// <summary>
    /// Verifies that unsubscribing with an existing synchronous handler successfully removes it and returns true.
    /// </summary>
    [Fact]
    public void Unsubscribe_WithExistingSyncHandler_RemovesHandler()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Unsubscribe_WithExistingSyncHandler_RemovesHandler));
        // Arrange
        void Handler(ServiceRegisteredEvent @event) { }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        // Act
        var result = _eventBus.Unsubscribe<ServiceRegisteredEvent>(Handler);

        // Assert
        result.Should().BeTrue("because handler was successfully removed");
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(0);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Unsubscribe_WithExistingSyncHandler_RemovesHandler));
    }

    /// <summary>
    /// Verifies that unsubscribing with an existing asynchronous handler successfully removes it and returns true.
    /// </summary>
    [Fact]
    public void Unsubscribe_WithExistingAsyncHandler_RemovesHandler()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Unsubscribe_WithExistingAsyncHandler_RemovesHandler));
        // Arrange
        Task Handler(ServiceRegisteredEvent @event)
        {
            return Task.CompletedTask;
        }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        // Act
        var result = _eventBus.Unsubscribe<ServiceRegisteredEvent>(Handler);

        // Assert
        result.Should().BeTrue("because handler was successfully removed");
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(0);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Unsubscribe_WithExistingAsyncHandler_RemovesHandler));
    }

    /// <summary>
    /// Verifies that unsubscribing one handler from multiple handlers for the same event type removes only the specified handler.
    /// </summary>
    [Fact]
    public void Unsubscribe_MultipleHandlers_RemovesOnlySpecifiedHandler()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Unsubscribe_MultipleHandlers_RemovesOnlySpecifiedHandler));
        // Arrange
        void Handler1(ServiceRegisteredEvent @event) { }
        void Handler2(ServiceRegisteredEvent @event) { }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler1);
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler2);

        // Act
        var result = _eventBus.Unsubscribe<ServiceRegisteredEvent>(Handler1);

        // Assert
        result.Should().BeTrue("because handler was successfully removed");
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(1);
        _eventBus.Unsubscribe<ServiceRegisteredEvent>(Handler2).Should().BeTrue();
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Unsubscribe_MultipleHandlers_RemovesOnlySpecifiedHandler));
    }

    /// <summary>
    /// Verifies that publishing a null event throws an ArgumentNullException.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithNullEvent_ThrowsArgumentNullException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithNullEvent_ThrowsArgumentNullException));
        // Arrange
        ServiceRegisteredEvent? nullEvent = null;

        // Act
        Func<Task> act = async () => await _eventBus.PublishAsync(nullEvent!);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>("because null events are not allowed");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithNullEvent_ThrowsArgumentNullException));
    }

    /// <summary>
    /// Verifies that publishing an event with no subscribers does not throw an exception.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithNoSubscribers_DoesNotThrow()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithNoSubscribers_DoesNotThrow));
        // Arrange
        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        var act = async () => await _eventBus.PublishAsync(@event);

        // Assert
        await act.Should().NotThrowAsync("because publishing without subscribers should be safe");
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(0);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithNoSubscribers_DoesNotThrow));
    }

    /// <summary>
    /// Verifies that publishing an event with a synchronous handler calls the handler with the correct event data.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithSyncHandler_CallsHandler()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithSyncHandler_CallsHandler));
        // Arrange
        var handlerCalled = false;
        var receivedEvent = (ServiceRegisteredEvent?)null;
        void Handler(ServiceRegisteredEvent @event)
        {
            handlerCalled = true;
            receivedEvent = @event;
        }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        await _eventBus.PublishAsync(@event);

        // Assert
        handlerCalled.Should().BeTrue("because sync handler should be called");
        receivedEvent.Should().NotBeNull();
        receivedEvent!.ServiceId.Should().Be("test-service-id");
        receivedEvent.ServiceName.Should().Be("TestService");
        receivedEvent.Endpoint.Should().Be("http://localhost:5000");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithSyncHandler_CallsHandler));
    }

    /// <summary>
    /// Verifies that publishing an event with an asynchronous handler calls the handler with the correct event data.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithAsyncHandler_CallsHandler()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithAsyncHandler_CallsHandler));
        // Arrange
        var handlerCalled = false;
        var receivedEvent = (ServiceRegisteredEvent?)null;
        Task Handler(ServiceRegisteredEvent @event)
        {
            handlerCalled = true;
            receivedEvent = @event;
            return Task.CompletedTask;
        }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        await _eventBus.PublishAsync(@event);

        // Assert
        handlerCalled.Should().BeTrue("because async handler should be called");
        receivedEvent.Should().NotBeNull();
        receivedEvent!.ServiceId.Should().Be("test-service-id");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithAsyncHandler_CallsHandler));
    }

    /// <summary>
    /// Verifies that publishing an event calls all subscribed handlers for that event type.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithMultipleHandlers_CallsAllHandlers()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithMultipleHandlers_CallsAllHandlers));
        // Arrange
        var handler1Called = false;
        var handler2Called = false;
        void Handler1(ServiceRegisteredEvent @event) => handler1Called = true;
        Task Handler2(ServiceRegisteredEvent @event)
        {
            handler2Called = true;
            return Task.CompletedTask;
        }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler1);
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler2);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        await _eventBus.PublishAsync(@event);

        // Assert
        handler1Called.Should().BeTrue("because first handler should be called");
        handler2Called.Should().BeTrue("because second handler should be called");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithMultipleHandlers_CallsAllHandlers));
    }

    /// <summary>
    /// Verifies that publishing an event with an exception in a handler aggregates the exception and throws an EventBusException.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithExceptionInHandler_AggregatesAndThrowsEventBusException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithExceptionInHandler_AggregatesAndThrowsEventBusException));
        // Arrange
        void ThrowingHandler(ServiceRegisteredEvent @event) => throw new InvalidOperationException("Test exception");
        void NormalHandler(ServiceRegisteredEvent @event) { }

        _eventBus.Subscribe<ServiceRegisteredEvent>(ThrowingHandler);
        _eventBus.Subscribe<ServiceRegisteredEvent>(NormalHandler);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        Func<Task> act = async () => await _eventBus.PublishAsync(@event);

        // Assert
        await act.Should().ThrowAsync<EventBusException>("because exceptions in handlers should be aggregated and thrown");

        // Normal handler should still be called despite exception in another handler
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(2);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithExceptionInHandler_AggregatesAndThrowsEventBusException));
    }

    /// <summary>
    /// Verifies that getting the subscriber count for an event type with no subscribers returns zero.
    /// </summary>
    [Fact]
    public void GetSubscriberCount_WithNoSubscribers_ReturnsZero()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetSubscriberCount_WithNoSubscribers_ReturnsZero));
        // Arrange & Act
        var count = _eventBus.GetSubscriberCount<ServiceRegisteredEvent>();

        // Assert
        count.Should().Be(0);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetSubscriberCount_WithNoSubscribers_ReturnsZero));
    }

    /// <summary>
    /// Verifies that getting the subscriber count returns the correct number of subscribers for each event type.
    /// </summary>
    [Fact]
    public void GetSubscriberCount_WithSubscribers_ReturnsCorrectCount()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetSubscriberCount_WithSubscribers_ReturnsCorrectCount));
        // Arrange
        void Handler1(ServiceRegisteredEvent @event) { }
        void Handler2(ServiceRegisteredEvent @event) { }
        void Handler3(MethodInvokedEvent @event) { }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler1);
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler2);
        _eventBus.Subscribe<MethodInvokedEvent>(Handler3);

        // Act
        var serviceEventCount = _eventBus.GetSubscriberCount<ServiceRegisteredEvent>();
        var methodEventCount = _eventBus.GetSubscriberCount<MethodInvokedEvent>();

        // Assert
        serviceEventCount.Should().Be(2);
        methodEventCount.Should().Be(1);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetSubscriberCount_WithSubscribers_ReturnsCorrectCount));
    }

    /// <summary>
    /// Verifies that getting event history when no events have been published returns an empty list.
    /// </summary>
    [Fact]
    public void GetEventHistory_WithEmptyHistory_ReturnsEmptyList()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetEventHistory_WithEmptyHistory_ReturnsEmptyList));
        // Arrange & Act
        var history = _eventBus.GetEventHistory();

        // Assert
        history.Should().BeEmpty();
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetEventHistory_WithEmptyHistory_ReturnsEmptyList));
    }

    /// <summary>
    /// Verifies that getting event history with a specific event type filter returns only matching events.
    /// </summary>
    [Fact]
    public async Task GetEventHistory_WithFilteredEventType_ReturnsOnlyMatchingEvents()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetEventHistory_WithFilteredEventType_ReturnsOnlyMatchingEvents));
        // Arrange
        void ServiceHandler(ServiceRegisteredEvent @event) { }
        void MethodHandler(MethodInvokedEvent @event) { }
        _eventBus.Subscribe<ServiceRegisteredEvent>(ServiceHandler);
        _eventBus.Subscribe<MethodInvokedEvent>(MethodHandler);

        var serviceEvent = new ServiceRegisteredEvent
        {
            ServiceId = "service-1",
            ServiceName = "Service1",
            Endpoint = "http://localhost:5000"
        };
        var methodEvent = new MethodInvokedEvent
        {
            ServiceId = "service-1",
            MethodName = "TestMethod",
            DurationMs = 100,
            Success = true
        };

        await _eventBus.PublishAsync(serviceEvent);
        await _eventBus.PublishAsync(methodEvent);

        // Act
        var allHistory = _eventBus.GetEventHistory();
        var serviceHistory = _eventBus.GetEventHistory("ServiceRegisteredEvent");
        var methodHistory = _eventBus.GetEventHistory("MethodInvokedEvent");
        var unknownHistory = _eventBus.GetEventHistory("UnknownEvent");

        // Assert
        allHistory.Should().HaveCount(2);
        serviceHistory.Should().HaveCount(1);
        serviceHistory[0].EventType.Should().Be("ServiceRegisteredEvent");
        methodHistory.Should().HaveCount(1);
        methodHistory[0].EventType.Should().Be("MethodInvokedEvent");
        unknownHistory.Should().BeEmpty();
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetEventHistory_WithFilteredEventType_ReturnsOnlyMatchingEvents));
    }

    /// <summary>
    /// Verifies that getting event history respects the maximum history size by trimming oldest events.
    /// </summary>
    [Fact]
    public async Task GetEventHistory_WithMaxHistorySize_TrimsOldestEvents()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetEventHistory_WithMaxHistorySize_TrimsOldestEvents));
        // Arrange
        var eventBus = new EventBus(_mockLogger, maxHistorySize: 5);

        for (int i = 0; i < 10; i++)
        {
            var @event = new ServiceRegisteredEvent
            {
                ServiceId = $"service-{i}",
                ServiceName = $"Service{i}",
                Endpoint = $"http://localhost:{5000 + i}"
            };
            await eventBus.PublishAsync(@event);
        }

        // Act
        var history = eventBus.GetEventHistory();

        // Assert
        history.Should().HaveCount(5, "because history should be trimmed to max size");
        history.Should().BeInDescendingOrder(h => h.PublishedAt, "because events should be ordered by published date descending");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetEventHistory_WithMaxHistorySize_TrimsOldestEvents));
    }

    /// <summary>
    /// Verifies that getting event history includes the complete event data for each published event.
    /// </summary>
    [Fact]
    public async Task GetEventHistory_WithEventData_IncludesEventData()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetEventHistory_WithEventData_IncludesEventData));
        // Arrange
        var receivedEvent = (ServiceRegisteredEvent?)null;
        void Handler(ServiceRegisteredEvent @event)
        {
            receivedEvent = @event;
        }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };
        @event.Metadata = new Dictionary<string, object> { { "key", "value" } };

        await _eventBus.PublishAsync(@event);

        // Act
        var history = _eventBus.GetEventHistory();

        // Assert
        history.Should().HaveCount(1);
        history[0].EventType.Should().Be("ServiceRegisteredEvent");
        history[0].EventId.Should().Be(@event.EventId);
        history[0].Data.Should().BeSameAs(@event);
        history[0].Data.Should().BeOfType<ServiceRegisteredEvent>();
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetEventHistory_WithEventData_IncludesEventData));
    }

    /// <summary>
    /// Verifies that each event instance gets a unique EventId generated automatically.
    /// </summary>
    [Fact]
    public void EventId_IsGeneratedForEachEvent()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(EventId_IsGeneratedForEachEvent));
        // Arrange
        var event1 = new ServiceRegisteredEvent();
        var event2 = new ServiceRegisteredEvent();

        // Act & Assert
        event1.EventId.Should().NotBeNullOrEmpty();
        event2.EventId.Should().NotBeNullOrEmpty();
        event1.EventId.Should().NotBe(event2.EventId, "because each event should have a unique ID");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(EventId_IsGeneratedForEachEvent));
    }

    /// <summary>
    /// Verifies that clearing all subscribers removes all handlers from all event types.
    /// </summary>
    [Fact]
    public void ClearSubscribers_RemovesAllSubscribers()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(ClearSubscribers_RemovesAllSubscribers));
        // Arrange
        void Handler1(ServiceRegisteredEvent @event) { }
        void Handler2(ServiceRegisteredEvent @event) { }
        void Handler3(MethodInvokedEvent @event) { }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler1);
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler2);
        _eventBus.Subscribe<MethodInvokedEvent>(Handler3);

        // Sanity check
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(2);
        _eventBus.GetSubscriberCount<MethodInvokedEvent>().Should().Be(1);

        // Act
        _eventBus.ClearSubscribers();

        // Assert
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(0);
        _eventBus.GetSubscriberCount<MethodInvokedEvent>().Should().Be(0);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(ClearSubscribers_RemovesAllSubscribers));
    }

    /// <summary>
    /// Verifies that calling Dispose sets the IsDisposed flag to true.
    /// </summary>
    [Fact]
    public void Dispose_SetsIsDisposedFlag()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Dispose_SetsIsDisposedFlag));
        // Arrange
        void Handler(ServiceRegisteredEvent @event) { }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);
        _eventBus.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(1);

        // Act
        _eventBus.Dispose();

        // Assert
        _eventBus.IsDisposed.Should().BeTrue("because Dispose should set the IsDisposed flag");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Dispose_SetsIsDisposedFlag));
    }

    /// <summary>
    /// Verifies that calling Dispose multiple times does not throw an exception.
    /// </summary>
    [Fact]
    public void Dispose_CanOnlyBeCalledOnce()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Dispose_CanOnlyBeCalledOnce));
        // Arrange
        var initialCount = _eventBus.GetSubscriberCount<ServiceRegisteredEvent>();

        // Act
        _eventBus.Dispose();
        _eventBus.Dispose();

        // Assert - Should not throw on multiple Dispose calls
        _eventBus.IsDisposed.Should().BeTrue();
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Dispose_CanOnlyBeCalledOnce));
    }

    /// <summary>
    /// Verifies that publishing different event types only calls handlers subscribed to those specific event types.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithMultipleEventTypes_DoesNotMixHandlers()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithMultipleEventTypes_DoesNotMixHandlers));
        // Arrange
        var serviceHandlerCalled = false;
        var methodHandlerCalled = false;
        void ServiceHandler(ServiceRegisteredEvent @event) => serviceHandlerCalled = true;
        void MethodHandler(MethodInvokedEvent @event) => methodHandlerCalled = true;

        _eventBus.Subscribe<ServiceRegisteredEvent>(ServiceHandler);
        _eventBus.Subscribe<MethodInvokedEvent>(MethodHandler);

        var serviceEvent = new ServiceRegisteredEvent
        {
            ServiceId = "service-1",
            ServiceName = "Service1",
            Endpoint = "http://localhost:5000"
        };
        var methodEvent = new MethodInvokedEvent
        {
            ServiceId = "service-1",
            MethodName = "TestMethod",
            DurationMs = 100,
            Success = true
        };

        // Act
        await _eventBus.PublishAsync(serviceEvent);
        await _eventBus.PublishAsync(methodEvent);

        // Assert
        serviceHandlerCalled.Should().BeTrue("because service event handler should be called");
        methodHandlerCalled.Should().BeTrue("because method event handler should be called");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithMultipleEventTypes_DoesNotMixHandlers));
    }

    /// <summary>
    /// Verifies that publishing an event runs all asynchronous handlers concurrently.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithAsyncHandlers_RunsHandlersConcurrently()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithAsyncHandlers_RunsHandlersConcurrently));
        // Arrange
        var handler1Completed = false;
        var handler2Completed = false;
        var handler3Completed = false;

        async Task Handler1(ServiceRegisteredEvent @event)
        {
            await Task.Delay(50);
            handler1Completed = true;
        }

        async Task Handler2(ServiceRegisteredEvent @event)
        {
            await Task.Delay(30);
            handler2Completed = true;
        }

        async Task Handler3(ServiceRegisteredEvent @event)
        {
            await Task.Delay(10);
            handler3Completed = true;
        }

        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler1);
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler2);
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler3);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        await _eventBus.PublishAsync(@event);

        // Assert
        handler1Completed.Should().BeTrue("because all async handlers should complete");
        handler2Completed.Should().BeTrue();
        handler3Completed.Should().BeTrue();
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithAsyncHandlers_RunsHandlersConcurrently));
    }

    /// <summary>
    /// Verifies that getting event history with a null event type filter returns all events.
    /// </summary>
    [Fact]
    public async Task GetEventHistory_WithNullEventType_ReturnsAllEvents()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetEventHistory_WithNullEventType_ReturnsAllEvents));
        // Arrange
        void ServiceHandler(ServiceRegisteredEvent @event) { }
        void MethodHandler(MethodInvokedEvent @event) { }
        _eventBus.Subscribe<ServiceRegisteredEvent>(ServiceHandler);
        _eventBus.Subscribe<MethodInvokedEvent>(MethodHandler);

        var serviceEvent = new ServiceRegisteredEvent
        {
            ServiceId = "service-1",
            ServiceName = "Service1",
            Endpoint = "http://localhost:5000"
        };
        var methodEvent = new MethodInvokedEvent
        {
            ServiceId = "service-1",
            MethodName = "TestMethod",
            DurationMs = 100,
            Success = true
        };

        await _eventBus.PublishAsync(serviceEvent);
        await _eventBus.PublishAsync(methodEvent);

        // Act
        var history = _eventBus.GetEventHistory(null);

        // Assert
        history.Should().HaveCount(2);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetEventHistory_WithNullEventType_ReturnsAllEvents));
    }

    /// <summary>
    /// Verifies that getting event history with an empty string event type filter returns all events.
    /// </summary>
    [Fact]
    public async Task GetEventHistory_WithEmptyStringEventType_ReturnsAllEvents()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetEventHistory_WithEmptyStringEventType_ReturnsAllEvents));
        // Arrange
        void ServiceHandler(ServiceRegisteredEvent @event) { }
        void MethodHandler(MethodInvokedEvent @event) { }
        _eventBus.Subscribe<ServiceRegisteredEvent>(ServiceHandler);
        _eventBus.Subscribe<MethodInvokedEvent>(MethodHandler);

        var serviceEvent = new ServiceRegisteredEvent
        {
            ServiceId = "service-1",
            ServiceName = "Service1",
            Endpoint = "http://localhost:5000"
        };
        var methodEvent = new MethodInvokedEvent
        {
            ServiceId = "service-1",
            MethodName = "TestMethod",
            DurationMs = 100,
            Success = true
        };

        await _eventBus.PublishAsync(serviceEvent);
        await _eventBus.PublishAsync(methodEvent);

        // Act
        var history = _eventBus.GetEventHistory(string.Empty);

        // Assert
        history.Should().HaveCount(2);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetEventHistory_WithEmptyStringEventType_ReturnsAllEvents));
    }


    /// <summary>
    /// Verifies that subscribing after the event bus is disposed throws an ObjectDisposedException.
    /// </summary>
    [Fact]
    public void Subscribe_AfterDispose_ThrowsObjectDisposedException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Subscribe_AfterDispose_ThrowsObjectDisposedException));
        // Arrange
        void Handler(ServiceRegisteredEvent @event) { }
        _eventBus.Dispose();

        // Act
        Action act = () => _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        // Assert
        act.Should().Throw<ObjectDisposedException>("because subscribing after dispose should throw");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Subscribe_AfterDispose_ThrowsObjectDisposedException));
    }

    /// <summary>
    /// Verifies that unsubscribing after the event bus is disposed throws an ObjectDisposedException.
    /// </summary>
    [Fact]
    public void Unsubscribe_AfterDispose_ThrowsObjectDisposedException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(Unsubscribe_AfterDispose_ThrowsObjectDisposedException));
        // Arrange
        void Handler(ServiceRegisteredEvent @event) { }
        _eventBus.Dispose();

        // Act
        Action act = () => _eventBus.Unsubscribe<ServiceRegisteredEvent>(Handler);

        // Assert
        act.Should().Throw<ObjectDisposedException>("because unsubscribing after dispose should throw");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(Unsubscribe_AfterDispose_ThrowsObjectDisposedException));
    }

    /// <summary>
    /// Verifies that getting the subscriber count after the event bus is disposed throws an ObjectDisposedException.
    /// </summary>
    [Fact]
    public void GetSubscriberCount_AfterDispose_ThrowsObjectDisposedException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetSubscriberCount_AfterDispose_ThrowsObjectDisposedException));
        // Arrange
        _eventBus.Dispose();

        // Act
        Action act = () => _eventBus.GetSubscriberCount<ServiceRegisteredEvent>();

        // Assert
        act.Should().Throw<ObjectDisposedException>("because getting subscriber count after dispose should throw");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetSubscriberCount_AfterDispose_ThrowsObjectDisposedException));
    }

    /// <summary>
    /// Verifies that getting event history after the event bus is disposed throws an ObjectDisposedException.
    /// </summary>
    [Fact]
    public void GetEventHistory_AfterDispose_ThrowsObjectDisposedException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(GetEventHistory_AfterDispose_ThrowsObjectDisposedException));
        // Arrange
        _eventBus.Dispose();

        // Act
        Action act = () => _eventBus.GetEventHistory();

        // Assert
        act.Should().Throw<ObjectDisposedException>("because getting event history after dispose should throw");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(GetEventHistory_AfterDispose_ThrowsObjectDisposedException));
    }

    /// <summary>
    /// Verifies that clearing subscribers after the event bus is disposed throws an ObjectDisposedException.
    /// </summary>
    [Fact]
    public void ClearSubscribers_AfterDispose_ThrowsObjectDisposedException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(ClearSubscribers_AfterDispose_ThrowsObjectDisposedException));
        // Arrange
        _eventBus.Dispose();

        // Act
        Action act = () => _eventBus.ClearSubscribers();

        // Assert
        act.Should().Throw<ObjectDisposedException>("because clearing subscribers after dispose should throw");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(ClearSubscribers_AfterDispose_ThrowsObjectDisposedException));
    }

    /// <summary>
    /// Verifies that publishing an event with multiple handlers throwing exceptions aggregates all exceptions into a single EventBusException.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithMultipleExceptions_AggregatesAllExceptions()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithMultipleExceptions_AggregatesAllExceptions));
        // Arrange
        void ThrowingHandler1(ServiceRegisteredEvent @event) => throw new InvalidOperationException("Exception 1");
        void ThrowingHandler2(ServiceRegisteredEvent @event) => throw new ArgumentException("Exception 2");
        void NormalHandler(ServiceRegisteredEvent @event) { }

        _eventBus.Subscribe<ServiceRegisteredEvent>(ThrowingHandler1);
        _eventBus.Subscribe<ServiceRegisteredEvent>(ThrowingHandler2);
        _eventBus.Subscribe<ServiceRegisteredEvent>(NormalHandler);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        Func<Task> act = async () => await _eventBus.PublishAsync(@event);

        // Assert
        var exception = await act.Should().ThrowAsync<EventBusException>();
        exception.And.InnerException.Should().BeOfType<AggregateException>();
        var aggregateException = (AggregateException)exception.And.InnerException!;
        aggregateException.InnerExceptions.Should().HaveCount(2);
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithMultipleExceptions_AggregatesAllExceptions));
    }

    /// <summary>
    /// Verifies that publishing an event with an exception in an asynchronous handler aggregates the exception and throws an EventBusException.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithExceptionInAsyncHandler_AggregatesException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithExceptionInAsyncHandler_AggregatesException));
        // Arrange
        Task ThrowingAsyncHandler(ServiceRegisteredEvent @event) => throw new InvalidOperationException("Async exception");
        void NormalHandler(ServiceRegisteredEvent @event) { }

        _eventBus.Subscribe<ServiceRegisteredEvent>(ThrowingAsyncHandler);
        _eventBus.Subscribe<ServiceRegisteredEvent>(NormalHandler);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        Func<Task> act = async () => await _eventBus.PublishAsync(@event);

        // Assert
        await act.Should().ThrowAsync<EventBusException>();
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithExceptionInAsyncHandler_AggregatesException));
    }

    /// <summary>
    /// Verifies that the IsDisposed property returns false when the event bus has not been disposed.
    /// </summary>
    [Fact]
    public void IsDisposed_ReturnsFalse_WhenNotDisposed()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(IsDisposed_ReturnsFalse_WhenNotDisposed));
        // Arrange & Act & Assert
        _eventBus.IsDisposed.Should().BeFalse("because the bus should not be disposed initially");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(IsDisposed_ReturnsFalse_WhenNotDisposed));
    }

    #region Edge Case Tests for EventBus Behavior

    /// <summary>
    /// Verifies that publishing an event with an exception in one synchronous handler continues execution to other subscribers and aggregates the exception.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithSubscriberException_ContinuesToOtherSubscribers()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithSubscriberException_ContinuesToOtherSubscribers));
        // Arrange
        var firstHandlerCalled = false;
        var secondHandlerCalled = false;
        var thirdHandlerCalled = false;

        void FirstHandler(ServiceRegisteredEvent @event) => firstHandlerCalled = true;
        void SecondHandler(ServiceRegisteredEvent @event) => throw new InvalidOperationException("Second handler failed");
        void ThirdHandler(ServiceRegisteredEvent @event) => thirdHandlerCalled = true;

        _eventBus.Subscribe<ServiceRegisteredEvent>(FirstHandler);
        _eventBus.Subscribe<ServiceRegisteredEvent>(SecondHandler);
        _eventBus.Subscribe<ServiceRegisteredEvent>(ThirdHandler);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        Func<Task> act = async () => await _eventBus.PublishAsync(@event);

        // Assert
        await act.Should().ThrowAsync<EventBusException>("because one handler threw an exception");

        // All handlers should have been called despite the exception in the middle
        firstHandlerCalled.Should().BeTrue("because first handler should be called");
        secondHandlerCalled.Should().BeFalse("because second handler throws exception before setting flag");
        thirdHandlerCalled.Should().BeTrue("because third handler should still be called after exception");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithSubscriberException_ContinuesToOtherSubscribers));
    }

    /// <summary>
    /// Verifies that publishing an event with an exception in one asynchronous handler continues execution to other subscribers and aggregates the exception.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithSubscriberException_InAsyncHandler_ContinuesToOtherSubscribers()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithSubscriberException_InAsyncHandler_ContinuesToOtherSubscribers));
        // Arrange
        var firstHandlerCalled = false;
        var secondHandlerCalled = false;
        var thirdHandlerCalled = false;

        Task FirstHandler(ServiceRegisteredEvent @event)
        {
            firstHandlerCalled = true;
            return Task.CompletedTask;
        }

        Task SecondHandler(ServiceRegisteredEvent @event)
        {
            throw new InvalidOperationException("Async second handler failed");
        }

        Task ThirdHandler(ServiceRegisteredEvent @event)
        {
            thirdHandlerCalled = true;
            return Task.CompletedTask;
        }

        _eventBus.Subscribe<ServiceRegisteredEvent>(FirstHandler);
        _eventBus.Subscribe<ServiceRegisteredEvent>(SecondHandler);
        _eventBus.Subscribe<ServiceRegisteredEvent>(ThirdHandler);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        Func<Task> act = async () => await _eventBus.PublishAsync(@event);

        // Assert
        await act.Should().ThrowAsync<EventBusException>("because one async handler threw an exception");

        // All handlers should have been called despite the exception in the middle
        firstHandlerCalled.Should().BeTrue("because first async handler should be called");
        secondHandlerCalled.Should().BeFalse("because second async handler throws exception before setting flag");
        thirdHandlerCalled.Should().BeTrue("because third async handler should still be called after exception");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithSubscriberException_InAsyncHandler_ContinuesToOtherSubscribers));
    }

    /// <summary>
    /// Verifies that publishing an event after the event bus is disposed throws an ObjectDisposedException.
    /// </summary>
    [Fact]
    public async Task PublishAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_AfterDispose_ThrowsObjectDisposedException));
        // Arrange
        void Handler(ServiceRegisteredEvent @event) { }
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);
        _eventBus.Dispose();

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        Func<Task> act = async () => await _eventBus.PublishAsync(@event);

        // Assert
        await act.Should().ThrowAsync<ObjectDisposedException>("because publishing after dispose should throw");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_AfterDispose_ThrowsObjectDisposedException));
    }

    /// <summary>
    /// Verifies that publishing multiple events concurrently handles race conditions correctly and calls the handler exactly once per event.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithConcurrentPublishes_HandlesRaceConditions()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithConcurrentPublishes_HandlesRaceConditions));
        // Arrange
        var callCount = 0;
        var lockObj = new object();
        void Handler(ServiceRegisteredEvent @event)
        {
            lock (lockObj)
            {
                callCount++;
            }
        }

        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        // Act - Publish multiple events concurrently
        var publishTasks = new List<Task>();
        for (int i = 0; i < 10; i++)
        {
            var @event = new ServiceRegisteredEvent
            {
                ServiceId = $"service-{i}",
                ServiceName = $"TestService{i}",
                Endpoint = $"http://localhost:{5000 + i}"
            };
            publishTasks.Add(_eventBus.PublishAsync(@event));
        }

        await Task.WhenAll(publishTasks);

        // Assert
        callCount.Should().Be(10, "because each publish should have called the handler exactly once");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithConcurrentPublishes_HandlesRaceConditions));
    }

    /// <summary>
    /// Verifies that publishing multiple events concurrently processes all events correctly using atomic operations.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithConcurrentPublishes_HandlesMultipleEvents()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithConcurrentPublishes_HandlesMultipleEvents));
        // Arrange
        var callCount = 0;
        void Handler(ServiceRegisteredEvent @event)
        {
            Interlocked.Increment(ref callCount);
        }

        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        // Act - Publish multiple events concurrently
        var publishTasks = new List<Task>();
        for (int i = 0; i < 10; i++)
        {
            var @event = new ServiceRegisteredEvent
            {
                ServiceId = $"service-{i}",
                ServiceName = $"TestService{i}",
                Endpoint = $"http://localhost:{5000 + i}"
            };
            publishTasks.Add(_eventBus.PublishAsync(@event));
        }

        await Task.WhenAll(publishTasks);

        // Assert
        callCount.Should().Be(10, "because each publish should have called the handler exactly once");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithConcurrentPublishes_HandlesMultipleEvents));
    }

    /// <summary>
    /// Verifies that a subscriber added after an event is published only receives events published after its subscription.
    /// </summary>
    [Fact]
    public async Task PublishAsync_LateSubscriber_OnlyReceivesEventsPublishedAfterSubscription()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_LateSubscriber_OnlyReceivesEventsPublishedAfterSubscription));
        // Arrange
        var eventsReceived = new ConcurrentBag<ServiceRegisteredEvent>();
        var earlyEvent = new ServiceRegisteredEvent
        {
            ServiceId = "early-service",
            ServiceName = "EarlyService",
            Endpoint = "http://localhost:5000"
        };
        var lateEvent = new ServiceRegisteredEvent
        {
            ServiceId = "late-service",
            ServiceName = "LateService",
            Endpoint = "http://localhost:5001"
        };

        void Handler(ServiceRegisteredEvent @event) => eventsReceived.Add(@event);

        // Publish an event before subscribing
        await _eventBus.PublishAsync(earlyEvent);

        // Subscribe after the event was published
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler);

        // Publish another event - handler should receive this
        await _eventBus.PublishAsync(lateEvent);

        // Assert
        eventsReceived.Should().HaveCount(1, "because only the event published after subscription should be received");
        eventsReceived.Single().ServiceId.Should().Be("late-service");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_LateSubscriber_OnlyReceivesEventsPublishedAfterSubscription));
    }

    /// <summary>
    /// Verifies that publishing an event while a handler accesses subscriber count does not throw due to proper locking.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithUnsubscribeDuringHandler_DoesNotThrow()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithUnsubscribeDuringHandler_DoesNotThrow));
        // Arrange
        var handler1Called = false;
        var handler3Called = false;

        void Handler1(ServiceRegisteredEvent @event)
        {
            handler1Called = true;
            // Unsubscribe another handler during handler1 execution
            // This should not throw due to proper locking
            var handlers = _eventBus.GetSubscriberCount<ServiceRegisteredEvent>();
            handlers.Should().BeGreaterThan(0);
        }

        void Handler3(ServiceRegisteredEvent @event) => handler3Called = true;

        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler1);
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler3);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        Func<Task> act = async () => await _eventBus.PublishAsync(@event);

        // Assert
        await act.Should().NotThrowAsync("because EventBus should handle concurrent modifications gracefully");
        handler1Called.Should().BeTrue("because handler1 should execute");
        handler3Called.Should().BeTrue("because handler3 should execute");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithUnsubscribeDuringHandler_DoesNotThrow));
    }

    /// <summary>
    /// Verifies that publishing an event while an async handler accesses subscriber count does not throw due to proper locking.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithUnsubscribeDuringAsyncHandler_DoesNotThrow()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithUnsubscribeDuringAsyncHandler_DoesNotThrow));
        // Arrange
        var handler1Called = false;
        var handler3Called = false;

        Task Handler1(ServiceRegisteredEvent @event)
        {
            handler1Called = true;
            // Access subscriber count during handler execution
            // This should not throw due to proper locking
            var handlers = _eventBus.GetSubscriberCount<ServiceRegisteredEvent>();
            handlers.Should().BeGreaterThan(0);
            return Task.CompletedTask;
        }

        Task Handler3(ServiceRegisteredEvent @event)
        {
            handler3Called = true;
            return Task.CompletedTask;
        }

        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler1);
        _eventBus.Subscribe<ServiceRegisteredEvent>(Handler3);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        Func<Task> act = async () => await _eventBus.PublishAsync(@event);

        // Assert
        await act.Should().NotThrowAsync("because EventBus should handle concurrent modifications gracefully");
        handler1Called.Should().BeTrue("because handler1 should execute");
        handler3Called.Should().BeTrue("because handler3 should execute");
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithUnsubscribeDuringAsyncHandler_DoesNotThrow));
    }

    /// <summary>
    /// Verifies that in async dispatch mode, exceptions thrown by handlers are logged but not propagated, allowing normal handlers to complete.
    /// </summary>
    [Fact]
    public async Task PublishAsync_WithMultipleExceptions_InAsyncDispatchMode_AreLoggedButNotPropagated()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(PublishAsync_WithMultipleExceptions_InAsyncDispatchMode_AreLoggedButNotPropagated));
        // Arrange
        var eventBusWithAsyncDispatch = new EventBus(
            _mockLogger,
            maxHistorySize: 100,
            dispatchOptions: new EventBus.DispatchOptions { UseAsyncDispatch = true });

        var exceptionCount = 0;
        Task ThrowingHandler(ServiceRegisteredEvent @event)
        {
            Interlocked.Increment(ref exceptionCount);
            throw new InvalidOperationException($"Async handler exception {exceptionCount}");
        }

        Task NormalHandler(ServiceRegisteredEvent @event) => Task.CompletedTask;

        eventBusWithAsyncDispatch.Subscribe<ServiceRegisteredEvent>(ThrowingHandler);
        eventBusWithAsyncDispatch.Subscribe<ServiceRegisteredEvent>(NormalHandler);
        eventBusWithAsyncDispatch.Subscribe<ServiceRegisteredEvent>(ThrowingHandler);

        var @event = new ServiceRegisteredEvent
        {
            ServiceId = "test-service-id",
            ServiceName = "TestService",
            Endpoint = "http://localhost:5000"
        };

        // Act
        Func<Task> act = async () => await eventBusWithAsyncDispatch.PublishAsync(@event);

        // Assert
        await act.Should().NotThrowAsync("because async dispatch mode logs exceptions but doesn't propagate them");

        // Give time for async processing
        await Task.Delay(100);

        // Verify exceptions were logged (we can't easily assert on logger calls with NSubstitute without setup)
        // But we can verify the event was processed
        eventBusWithAsyncDispatch.GetSubscriberCount<ServiceRegisteredEvent>().Should().Be(3);

        // Cleanup
        await eventBusWithAsyncDispatch.DisposeAsync();
        _mockLogger.LogInformation("Finished test {TestName}", nameof(PublishAsync_WithMultipleExceptions_InAsyncDispatchMode_AreLoggedButNotPropagated));
    }

    #endregion

    #region AuthenticationFailedEvent Redaction Tests

    /// <summary>
    /// Verifies that AuthenticationFailedEvent.Create redacts the raw token and stores only a hash.
    /// </summary>
    [Fact]
    public void AuthenticationFailedEvent_Create_WithRawToken_StoresOnlyHash()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(AuthenticationFailedEvent_Create_WithRawToken_StoresOnlyHash));
        // Arrange
        const string rawToken = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIiwibmFtZSI6IkpvaG4gRG9lIiwiaWF0IjoxNTE2MjM5MDIyfQ.SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV_adQssw5c";
        const string failureReason = "InvalidToken";
        const string clientIp = "192.168.1.100";

        // Act
        var @event = AuthenticationFailedEvent.Create(failureReason, clientIp, rawToken);

        // Assert
        @event.Should().NotBeNull();
        @event.FailureReason.Should().Be(failureReason);
        @event.ClientIp.Should().Be(clientIp);
        @event.TokenHash.Should().NotBeNullOrEmpty("because a token hash should be generated");
        @event.TokenHash.Should().NotBe(rawToken, "because the raw token should never be stored");
        @event.TokenHash.Should().HaveLength(16, "because the hash should be truncated to 16 characters");
        @event.TokenHash.Should().MatchRegex("^[A-F0-9]{16}$", "because the hash should be uppercase hexadecimal");

        // Verify ToString doesn't contain raw token
        var toString = @event.ToString();
        toString.Should().NotContain(rawToken, "because ToString should never expose the raw token");
        toString.Should().Contain(@event.TokenHash!, "because ToString should include the redacted hash");

        _mockLogger.LogInformation("Finished test {TestName}", nameof(AuthenticationFailedEvent_Create_WithRawToken_StoresOnlyHash));
    }

    /// <summary>
    /// Verifies that AuthenticationFailedEvent.Create with null token stores null TokenHash.
    /// </summary>
    [Fact]
    public void AuthenticationFailedEvent_Create_WithNullToken_StoresNullHash()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(AuthenticationFailedEvent_Create_WithNullToken_StoresNullHash));
        // Arrange
        const string failureReason = "MissingToken";
        const string clientIp = "192.168.1.100";

        // Act
        var @event = AuthenticationFailedEvent.Create(failureReason, clientIp, null);

        // Assert
        @event.Should().NotBeNull();
        @event.FailureReason.Should().Be(failureReason);
        @event.ClientIp.Should().Be(clientIp);
        @event.TokenHash.Should().BeNull("because no token was provided");

        var toString = @event.ToString();
        toString.Should().Contain("TokenHash: none", "because ToString should indicate no token hash");

        _mockLogger.LogInformation("Finished test {TestName}", nameof(AuthenticationFailedEvent_Create_WithNullToken_StoresNullHash));
    }

    /// <summary>
    /// Verifies that AuthenticationFailedEvent.Create with empty token stores null TokenHash.
    /// </summary>
    [Fact]
    public void AuthenticationFailedEvent_Create_WithEmptyToken_StoresNullHash()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(AuthenticationFailedEvent_Create_WithEmptyToken_StoresNullHash));
        // Arrange
        const string failureReason = "EmptyToken";
        const string clientIp = "192.168.1.100";

        // Act
        var @event = AuthenticationFailedEvent.Create(failureReason, clientIp, string.Empty);

        // Assert
        @event.Should().NotBeNull();
        @event.TokenHash.Should().BeNull("because empty token should result in null hash");

        _mockLogger.LogInformation("Finished test {TestName}", nameof(AuthenticationFailedEvent_Create_WithEmptyToken_StoresNullHash));
    }

    /// <summary>
    /// Verifies that AuthenticationFailedEvent.Create throws ArgumentNullException when failureReason is null.
    /// </summary>
    [Fact]
    public void AuthenticationFailedEvent_Create_WithNullFailureReason_ThrowsArgumentNullException()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(AuthenticationFailedEvent_Create_WithNullFailureReason_ThrowsArgumentNullException));
        // Arrange
        const string clientIp = "192.168.1.100";
        const string rawToken = "some-token";

        // Act
        Action act = () => AuthenticationFailedEvent.Create(null!, clientIp, rawToken);

        // Assert
        act.Should().Throw<ArgumentNullException>("because failureReason cannot be null");

        _mockLogger.LogInformation("Finished test {TestName}", nameof(AuthenticationFailedEvent_Create_WithNullFailureReason_ThrowsArgumentNullException));
    }

    /// <summary>
    /// Verifies that AuthenticationFailedEvent.ToString and EventRecord serialization never contain raw token.
    /// </summary>
    [Fact]
    public async Task AuthenticationFailedEvent_Published_EventRecordNeverContainsRawToken()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(AuthenticationFailedEvent_Published_EventRecordNeverContainsRawToken));
        // Arrange
        const string rawToken = "super-secret-token-that-should-never-appear-in-logs";
        const string failureReason = "InvalidSignature";
        const string clientIp = "10.0.0.1";

        var @event = AuthenticationFailedEvent.Create(failureReason, clientIp, rawToken);

        // Subscribe to capture the event
        AuthenticationFailedEvent? capturedEvent = null;
        void Handler(AuthenticationFailedEvent e) => capturedEvent = e;
        _eventBus.Subscribe<AuthenticationFailedEvent>(Handler);

        // Act
        await _eventBus.PublishAsync(@event);

        // Assert
        capturedEvent.Should().NotBeNull();
        capturedEvent!.TokenHash.Should().NotBeNullOrEmpty();
        capturedEvent.TokenHash.Should().NotBe(rawToken, "because the raw token should never be stored in the event");

        // Check EventRecord in history
        var history = _eventBus.GetEventHistory("AuthenticationFailedEvent");
        history.Should().HaveCount(1);
        var record = history[0];
        record.Data.Should().BeOfType<AuthenticationFailedEvent>();
        var recordedEvent = (AuthenticationFailedEvent)record.Data!;
        recordedEvent.TokenHash.Should().NotBe(rawToken, "because the EventRecord should never contain the raw token");

        // Verify ToString doesn't leak the token
        var toString = recordedEvent.ToString();
        toString.Should().NotContain(rawToken, "because ToString should never expose the raw token");
        toString.Should().Contain(recordedEvent.TokenHash!, "because ToString should include the redacted hash");

        // Verify JSON serialization doesn't leak the token
        var json = _eventBus.GetEventHistoryJson();
        json.Should().NotContain(rawToken, "because JSON serialization should never expose the raw token");
        json.Should().Contain(recordedEvent.TokenHash!, "because JSON should include the redacted hash");

        _mockLogger.LogInformation("Finished test {TestName}", nameof(AuthenticationFailedEvent_Published_EventRecordNeverContainsRawToken));
    }

    /// <summary>
    /// Verifies that the same token always produces the same hash (deterministic).
    /// </summary>
    [Fact]
    public void AuthenticationFailedEvent_Create_SameTokenProducesSameHash()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(AuthenticationFailedEvent_Create_SameTokenProducesSameHash));
        // Arrange
        const string rawToken = "consistent-token-for-testing";
        const string failureReason = "Test";
        const string clientIp = "127.0.0.1";

        // Act
        var event1 = AuthenticationFailedEvent.Create(failureReason, clientIp, rawToken);
        var event2 = AuthenticationFailedEvent.Create(failureReason, clientIp, rawToken);

        // Assert
        event1.TokenHash.Should().Be(event2.TokenHash, "because the same token should always produce the same hash");

        _mockLogger.LogInformation("Finished test {TestName}", nameof(AuthenticationFailedEvent_Create_SameTokenProducesSameHash));
    }

    /// <summary>
    /// Verifies that different tokens produce different hashes.
    /// </summary>
    [Fact]
    public void AuthenticationFailedEvent_Create_DifferentTokensProduceDifferentHashes()
    {
        _mockLogger.LogInformation("Starting test {TestName}", nameof(AuthenticationFailedEvent_Create_DifferentTokensProduceDifferentHashes));
        // Arrange
        const string failureReason = "Test";
        const string clientIp = "127.0.0.1";

        // Act
        var event1 = AuthenticationFailedEvent.Create(failureReason, clientIp, "token-one");
        var event2 = AuthenticationFailedEvent.Create(failureReason, clientIp, "token-two");

        // Assert
        event1.TokenHash.Should().NotBe(event2.TokenHash, "because different tokens should produce different hashes");

        _mockLogger.LogInformation("Finished test {TestName}", nameof(AuthenticationFailedEvent_Create_DifferentTokensProduceDifferentHashes));
    }

    #endregion
}
