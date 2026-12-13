using Microsoft.Extensions.Options;

namespace YetAnotherBusWrapper.Client.Hosting.Consumers;

public sealed class ConsumerWorkload
{
    private const ulong CpuWorkMultiplier = 6364136223846793005UL;
    private const ulong CpuWorkIncrement = 1442695040888963407UL;

    private readonly ConsumerWorkloadOptions _options;
    private readonly TimeProvider _timeProvider;
    private ulong _cpuWorkSink;

    public ConsumerWorkload(IOptions<ConsumerWorkloadOptions> options, TimeProvider timeProvider)
    {
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        byte[] heldAllocation = AllocateMessageBuffer();
        RunCpuWork();
        await DelayProcessingAsync(cancellationToken);
        GC.KeepAlive(heldAllocation);
        ThrowIfFailureIsInjected();
    }

    private byte[] AllocateMessageBuffer()
    {
        if (_options.AllocationBytesPerMessage == 0)
        {
            return [];
        }

        return new byte[_options.AllocationBytesPerMessage];
    }

    private void RunCpuWork()
    {
        ulong value = 0;
        for (int iteration = 0; iteration < _options.CpuWorkIterations; iteration++)
        {
            value = unchecked((value * CpuWorkMultiplier) + CpuWorkIncrement);
        }

        Volatile.Write(ref _cpuWorkSink, value);
    }

    private async Task DelayProcessingAsync(CancellationToken cancellationToken)
    {
        if (_options.ProcessingDelayMilliseconds == 0)
        {
            return;
        }

        await Task.Delay(
            TimeSpan.FromMilliseconds(_options.ProcessingDelayMilliseconds),
            _timeProvider,
            cancellationToken
        );
    }

    private void ThrowIfFailureIsInjected()
    {
        if (Random.Shared.NextDouble() >= _options.FailureRate)
        {
            return;
        }

        throw new InjectedConsumerFailureException(
            $"Injected consumer failure (configured failure rate {_options.FailureRate})."
        );
    }
}
