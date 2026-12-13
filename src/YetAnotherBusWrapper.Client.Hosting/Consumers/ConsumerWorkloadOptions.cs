using System.ComponentModel.DataAnnotations;

namespace YetAnotherBusWrapper.Client.Hosting.Consumers;

public sealed class ConsumerWorkloadOptions
{
    public const string SectionName = "ConsumerWorkload";

    [Range(0, int.MaxValue)]
    public int ProcessingDelayMilliseconds { get; set; }

    [Range(0, int.MaxValue)]
    public int CpuWorkIterations { get; set; }

    [Range(0, int.MaxValue)]
    public int AllocationBytesPerMessage { get; set; }

    [Range(0.0, 1.0)]
    public double FailureRate { get; set; }
}
