using YetAnotherBusWrapper.Client.Hosting.Metrics;

namespace YetAnotherBusWrapper.Client.Hosting.Consumers;

public sealed class ConsumerMessageProcessor
{
    private readonly ConsumerMetrics _metrics;
    private readonly ConsumerWorkload _workload;
    private readonly TimeProvider _timeProvider;

    public ConsumerMessageProcessor(ConsumerMetrics metrics, ConsumerWorkload workload, TimeProvider timeProvider)
    {
        _metrics = metrics;
        _workload = workload;
        _timeProvider = timeProvider;
    }

    public async Task ProcessAsync(string consumer, DateTimeOffset sentAt, CancellationToken cancellationToken)
    {
        _metrics.RecordReceived(consumer);
        _metrics.RecordEndToEndLatency(consumer, _timeProvider.GetUtcNow() - sentAt);
        await RunWorkloadAsync(consumer, cancellationToken);
    }

    private async Task RunWorkloadAsync(string consumer, CancellationToken cancellationToken)
    {
        try
        {
            await _workload.RunAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            _metrics.RecordFailed(consumer);
            throw;
        }
    }
}
