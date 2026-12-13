using System.Diagnostics.Metrics;

namespace YetAnotherBusWrapper.Client.Hosting.Metrics;

public sealed class ConsumerMetrics
{
    public const string MeterName = "YetAnotherBusWrapper.Client";
    public const string ReceivedMessagesInstrumentName = "yabw.client.consumer.messages.received";
    public const string FailedMessagesInstrumentName = "yabw.client.consumer.messages.failed";
    public const string EndToEndLatencyInstrumentName = "yabw.client.consumer.end_to_end_latency";
    public const string ConsumerTagName = "consumer";

    private readonly Counter<long> _receivedMessages;
    private readonly Counter<long> _failedMessages;
    private readonly Histogram<double> _endToEndLatency;

    public ConsumerMetrics(IMeterFactory meterFactory)
    {
        Meter meter = meterFactory.Create(MeterName);
        _receivedMessages = meter.CreateCounter<long>(
            ReceivedMessagesInstrumentName,
            "{message}",
            "Number of messages received by the consumer."
        );
        _failedMessages = meter.CreateCounter<long>(
            FailedMessagesInstrumentName,
            "{message}",
            "Number of message deliveries the consumer failed to handle."
        );
        _endToEndLatency = meter.CreateHistogram<double>(
            EndToEndLatencyInstrumentName,
            "ms",
            "Time from when the Sender API created a message to when the consumer started handling it."
        );
    }

    public void RecordReceived(string consumer)
    {
        _receivedMessages.Add(1, CreateConsumerTag(consumer));
    }

    public void RecordFailed(string consumer)
    {
        _failedMessages.Add(1, CreateConsumerTag(consumer));
    }

    public void RecordEndToEndLatency(string consumer, TimeSpan latency)
    {
        _endToEndLatency.Record(latency.TotalMilliseconds, CreateConsumerTag(consumer));
    }

    private static KeyValuePair<string, object?> CreateConsumerTag(string consumer)
    {
        return new KeyValuePair<string, object?>(ConsumerTagName, consumer);
    }
}
