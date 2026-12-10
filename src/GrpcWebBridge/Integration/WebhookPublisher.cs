#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =============================================================================

using System.Collections.Concurrent;
using System.Threading.Channels;
using GrpcWebBridge.Events;
using GrpcWebBridge.Utilities;

namespace GrpcWebBridge.Integration;

/// <summary>
/// Publishes events as HTTP webhooks to external endpoints.
/// Enables integration with external systems and monitoring tools.
/// Implements retry logic and event filtering.
/// </summary>
public sealed class WebhookPublisher : IDisposable
{
    /// <summary>
    /// Base delay in milliseconds used for webhook retry backoff.
    /// </summary>
    private const int BaseRetryDelayMs = 1000;

    /// <summary>
    /// Maximum delay in milliseconds applied to the final webhook retry attempt.
    /// </summary>
    private const int MaxRetryDelayMs = 10000;

    /// <summary>
    /// Exponent base for webhook retry backoff (delay doubles on each attempt).
    /// </summary>
    private const int RetryBackoffBase = 2;

    private readonly ILogger<WebhookPublisher> _logger;
    private readonly HttpClientFactory _httpClientFactory;
    private readonly ConcurrentDictionary<string, WebhookSubscription> _subscriptions;
    private readonly WebhookPublisherOptions _options;
    private readonly Channel<WebhookEvent> _eventQueue;
    private Task? _processingTask;
    private CancellationTokenSource? _cancellationTokenSource;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebhookPublisher"/> class.
    /// </summary>
    public WebhookPublisher(
        ILogger<WebhookPublisher> logger,
        HttpClientFactory httpClientFactory,
        WebhookPublisherOptions? options = null)
    {
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _subscriptions = new ConcurrentDictionary<string, WebhookSubscription>();
        _options = options ?? new WebhookPublisherOptions();
        _eventQueue = Channel.CreateUnbounded<WebhookEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        StartProcessing();
    }

    /// <summary>
    /// Subscribes to events and sends them to a webhook URL.
    /// </summary>
    public string Subscribe(
        string webhookUrl,
        string[] eventTypes,
        Dictionary<string, string>? headers = null,
        bool retryOnFailure = true)
    {
        if (string.IsNullOrEmpty(webhookUrl))
        {
            throw new ArgumentException("Webhook URL cannot be null or empty", nameof(webhookUrl));
        }

        // Validate URL
        if (!Uri.TryCreate(webhookUrl, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException($"Invalid webhook URL: {webhookUrl}");
        }

        var subscriptionId = Guid.NewGuid().ToString();
        var subscription = new WebhookSubscription
        {
            Id = subscriptionId,
            Url = webhookUrl,
            EventTypes = eventTypes ?? [],
            Headers = headers,
            RetryOnFailure = retryOnFailure,
            CreatedAt = DateTime.UtcNow,
            IsActive = true,
            FailureCount = 0
        };

        _subscriptions.TryAdd(subscriptionId, subscription);
        _logger.LogInformation(
            "Webhook subscription created: SubscriptionId={Id}, URL={URL}, EventTypes={Types}",
            subscriptionId, webhookUrl, string.Join(",", eventTypes));

        return subscriptionId;
    }

    /// <summary>
    /// Unsubscribes a webhook.
    /// </summary>
    public bool Unsubscribe(string subscriptionId)
    {
        if (_subscriptions.TryRemove(subscriptionId, out var subscription))
        {
            _logger.LogInformation("Webhook subscription removed: SubscriptionId={Id}", subscriptionId);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Publishes an event to all matching webhook subscriptions.
    /// </summary>
    public async Task PublishEventAsync(EventBase @event)
    {
        if (@event is null)
        {
            throw new ArgumentNullException(nameof(@event));
        }

        var eventType = @event.GetType().Name;
        var matchingSubscriptions = _subscriptions.Values
            .Where(s => s.IsActive && (s.EventTypes.Length == 0 || s.EventTypes.Contains(eventType)))
            .ToList();

        if (matchingSubscriptions.Count == 0)
        {
            _logger.LogDebug("No webhook subscriptions found for event type: {EventType}", eventType);
            return;
        }

        foreach (var subscription in matchingSubscriptions)
        {
            var webhookEvent = new WebhookEvent
            {
                EventId = @event.EventId,
                EventType = eventType,
                Timestamp = DateTime.UtcNow,
                Payload = @event,
                SubscriptionId = subscription.Id,
                RetryCount = 0,
                MaxRetries = _options.MaxRetries
            };

            try
            {
                await _eventQueue.Writer.WriteAsync(webhookEvent).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to queue webhook event: EventType={EventType}", eventType);
            }
        }
    }

    /// <summary>
    /// Gets all active webhook subscriptions.
    /// </summary>
    public List<WebhookSubscription> GetSubscriptions()
    {
        return _subscriptions.Values.Where(s => s.IsActive).ToList();
    }

    /// <summary>
    /// Gets statistics about webhook publishing.
    /// </summary>
    public object GetStatistics()
    {
        var subscriptions = _subscriptions.Values.ToList();
        return new
        {
            totalSubscriptions = subscriptions.Count,
            activeSubscriptions = subscriptions.Count(s => s.IsActive),
            totalEventsSent = subscriptions.Sum(s => s.SuccessCount),
            totalEventsFailed = subscriptions.Sum(s => s.FailureCount),
            averageFailureRate = subscriptions.Count > 0
                ? Math.Round(subscriptions.Average(s => s.FailureCount / (double)(s.SuccessCount + s.FailureCount + 1)), 2)
                : 0
        };
    }

    /// <summary>
    /// Starts background processing of webhook events.
    /// </summary>
    private void StartProcessing()
    {
        _cancellationTokenSource = new CancellationTokenSource();
        _processingTask = Task.Run(() => ProcessWebhookEventsAsync(_cancellationTokenSource.Token));
        _logger.LogInformation("Webhook publisher processing started");
    }

    /// <summary>
    /// Processes queued webhook events.
    /// </summary>
    private async Task ProcessWebhookEventsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var webhookEvent in _eventQueue.Reader.ReadAllAsync(cancellationToken))
            {
                try
                {
                    if (_subscriptions.TryGetValue(webhookEvent.SubscriptionId, out var subscription))
                    {
                        await SendWebhookAsync(webhookEvent, subscription, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing webhook event: EventId={EventId}", webhookEvent.EventId);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Webhook publisher processing stopped");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in webhook processor");
        }
    }

    /// <summary>
    /// Sends a webhook to the subscription URL with exponential backoff retry logic (3 attempts, jitter).
    /// Retries only on 5xx server errors and timeouts.
    /// </summary>
    private async Task SendWebhookAsync(
        WebhookEvent webhookEvent,
        WebhookSubscription subscription,
        CancellationToken cancellationToken)
    {
        int retryCount = 0;
        int maxRetries = subscription.RetryOnFailure ? Math.Min(3, _options.MaxRetries) : 0;

        while (retryCount <= maxRetries)
        {
            try
            {
                var payload = new
                {
                    webhookEvent.EventId,
                    webhookEvent.EventType,
                    webhookEvent.Timestamp,
                    webhookEvent.Payload
                };

                var json = JsonUtility.Serialize(payload);
                using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

                using var response = await _httpClientFactory.SendAsync(
                    subscription.Url,
                    HttpMethod.Post,
                    content,
                    subscription.Headers,
                    "webhook",
                    cancellationToken).ConfigureAwait(false);

                // Only retry on 5xx server errors and timeouts
                if (response.IsSuccessStatusCode)
                {
                    subscription.IncrementSuccessCount();
                    subscription.LastSuccessfulDelivery = DateTime.UtcNow;
                    _logger.LogDebug("Webhook delivered successfully: SubscriptionId={Id}, EventType={Type}, Attempt={Attempt}",
                        subscription.Id, webhookEvent.EventType, retryCount + 1);
                    return;
                }
                else if (response.StatusCode >= System.Net.HttpStatusCode.InternalServerError)
                {
                    // Retry on 5xx errors
                    if (retryCount < maxRetries)
                    {
                        retryCount++;
                        int delayMs = CalculateRetryDelayWithJitter(retryCount, maxRetries);
                        _logger.LogWarning("Webhook delivery failed with 5xx error, retrying in {DelayMs}ms: SubscriptionId={Id}, EventType={Type}, Attempt={Attempt}/{MaxAttempts}, StatusCode={StatusCode}",
                            delayMs, subscription.Id, webhookEvent.EventType, retryCount, maxRetries + 1, (int)response.StatusCode);
                        await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                }

                // Non-retryable error
                throw new HttpRequestException($"Webhook request failed with status {response.StatusCode}");
            }
            catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
            {
                // Retry on timeout
                if (retryCount < maxRetries)
                {
                    retryCount++;
                    int delayMs = CalculateRetryDelayWithJitter(retryCount, maxRetries);
                    _logger.LogWarning(ex, "Webhook delivery timed out, retrying in {DelayMs}ms: SubscriptionId={Id}, EventType={Type}, Attempt={Attempt}/{MaxAttempts}",
                        delayMs, subscription.Id, webhookEvent.EventType, retryCount, maxRetries + 1);
                    await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                _logger.LogWarning(ex, "Webhook delivery timed out after retries: SubscriptionId={Id}, EventType={Type}",
                    subscription.Id, webhookEvent.EventType);

                break;
            }
            catch (Exception ex)
            {
                // Shutdown is not a delivery failure
                cancellationToken.ThrowIfCancellationRequested();

                _logger.LogWarning(ex, "Webhook delivery failed: SubscriptionId={Id}, Retry={Retry}/{Max}",
                    subscription.Id, retryCount, maxRetries);

                if (retryCount >= maxRetries)
                {
                    break;
                }

                retryCount++;
                int delayMs = CalculateRetryDelayWithJitter(retryCount, maxRetries);
                await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
            }
        }

        // Reached only when no attempt succeeded: count the event once, not once per attempt.
        RecordFailure(subscription);
    }

    /// <summary>
    /// Records one failed event for a subscription and disables it once the failure count exceeds the threshold.
    /// </summary>
    private void RecordFailure(WebhookSubscription subscription)
    {
        long failures = subscription.IncrementFailureCount();
        if (failures > _options.FailureThresholdForDisable)
        {
            subscription.IsActive = false;
            _logger.LogError("Webhook subscription disabled due to excessive failures: SubscriptionId={Id}",
                subscription.Id);
        }
    }

    /// <summary>
    /// Calculates retry delay with exponential backoff and jitter.
    /// </summary>
    private int CalculateRetryDelayWithJitter(int retryCount, int maxRetries)
    {
        // Base delay: exponential backoff (RetryBackoffBase^retryCount * BaseRetryDelayMs)
        double baseDelayMs = Math.Pow(RetryBackoffBase, retryCount) * BaseRetryDelayMs;

        // Add jitter: random factor between 0.5 and 1.5
        double jitterFactor = 0.5 + (Random.Shared.NextDouble() * 1.0);
        double delayWithJitter = baseDelayMs * jitterFactor;

        // Cap at reasonable maximum for last retry
        if (retryCount >= maxRetries - 1)
        {
            delayWithJitter = Math.Min(delayWithJitter, MaxRetryDelayMs); // Max 10 seconds for final retry
        }

        return (int)delayWithJitter;
    }

    /// <summary>
    /// Releases resources used by the webhook publisher.
    /// </summary>
    public void Dispose()
    {
        _cancellationTokenSource?.Cancel();
        _processingTask?.Wait(TimeSpan.FromSeconds(5));
        _eventQueue?.Writer.TryComplete();
        _cancellationTokenSource?.Dispose();
        _logger.LogInformation("Webhook publisher disposed");
    }
}

/// <summary>
/// Webhook subscription record.
/// </summary>
public sealed class WebhookSubscription
{
    /// <summary>
    /// Gets or sets the unique subscription identifier.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the webhook endpoint URL.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the event types accepted by the subscription.
    /// </summary>
    public string[] EventTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the HTTP headers sent with webhook requests.
    /// </summary>
    public Dictionary<string, string>? Headers { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether failed deliveries are retried.
    /// </summary>
    public bool RetryOnFailure { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the subscription is active.
    /// </summary>
    public bool IsActive { get; set; }

    /// <summary>
    /// Gets or sets the UTC date and time when the subscription was created.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets the UTC date and time of the last successful delivery.
    /// </summary>
    public DateTime? LastSuccessfulDelivery { get; set; }

    private long _successCount;
    private long _failureCount;

    /// <summary>
    /// Gets or sets the number of successful deliveries. Safe to read while deliveries are in progress.
    /// </summary>
    public long SuccessCount
    {
        get => Interlocked.Read(ref _successCount);
        set => Interlocked.Exchange(ref _successCount, value);
    }

    /// <summary>
    /// Gets or sets the number of events that failed after all retries. Counts one per event, not per attempt.
    /// Safe to read while deliveries are in progress.
    /// </summary>
    public long FailureCount
    {
        get => Interlocked.Read(ref _failureCount);
        set => Interlocked.Exchange(ref _failureCount, value);
    }

    /// <summary>
    /// Atomically increments <see cref="SuccessCount"/> and returns the new value.
    /// </summary>
    internal long IncrementSuccessCount() => Interlocked.Increment(ref _successCount);

    /// <summary>
    /// Atomically increments <see cref="FailureCount"/> and returns the new value.
    /// </summary>
    internal long IncrementFailureCount() => Interlocked.Increment(ref _failureCount);

    /// <summary>
    /// Returns a string that represents the webhook subscription.
    /// </summary>
    public override string ToString()
    {
        return $"Id={Id}, Url={Url}, EventTypes={EventTypes.Length}, IsActive={IsActive}, SuccessCount={SuccessCount}, FailureCount={FailureCount}";
    }
}

/// <summary>
/// Internal webhook event.
/// </summary>
public sealed class WebhookEvent
{
    /// <summary>
    /// Gets or sets the unique event identifier.
    /// </summary>
    public string EventId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the event type.
    /// </summary>
    public string EventType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the UTC date and time when the webhook event was created.
    /// </summary>
    public DateTime Timestamp { get; set; }

    /// <summary>
    /// Gets or sets the event payload.
    /// </summary>
    public object? Payload { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the target subscription.
    /// </summary>
    public string SubscriptionId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the current retry count.
    /// </summary>
    public int RetryCount { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of retry attempts.
    /// </summary>
    public int MaxRetries { get; set; }

    /// <summary>
    /// Returns a string that represents the webhook event.
    /// </summary>
    public override string ToString()
    {
        return $"EventId={EventId}, EventType={EventType}, Timestamp={Timestamp:O}, SubscriptionId={SubscriptionId}, RetryCount={RetryCount}, MaxRetries={MaxRetries}";
    }
}

/// <summary>
/// Configuration options for webhook publisher.
/// </summary>
public sealed class WebhookPublisherOptions
{
    /// <summary>
    /// Gets or sets the maximum number of webhook delivery retries.
    /// </summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>
    /// Gets or sets the failure count above which a subscription is disabled.
    /// </summary>
    public int FailureThresholdForDisable { get; set; } = 10;

    /// <summary>
    /// Returns a string that represents the webhook publisher options.
    /// </summary>
    public override string ToString()
    {
        return $"MaxRetries={MaxRetries}, FailureThresholdForDisable={FailureThresholdForDisable}";
    }
}
