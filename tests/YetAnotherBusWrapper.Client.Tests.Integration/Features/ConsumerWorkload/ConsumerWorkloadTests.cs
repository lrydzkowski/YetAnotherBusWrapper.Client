using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Options;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;
using QueueConsumerApiProgram = YetAnotherBusWrapper.Client.QueueConsumerApi.Program;
using SenderApiProgram = YetAnotherBusWrapper.Client.SenderApi.Program;
using TopicConsumerApiProgram = YetAnotherBusWrapper.Client.TopicConsumerApi.Program;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.ConsumerWorkload;

[Collection(EmulatorTestCollection.CollectionName)]
public class ConsumerWorkloadTests
{
    private const string MeterName = "YetAnotherBusWrapper.Client";
    private const string FailedMessagesInstrumentName = "yabw.client.consumer.messages.failed";
    private const string EndToEndLatencyInstrumentName = "yabw.client.consumer.end_to_end_latency";
    private const int EmulatorMaxDeliveryCount = 10;

    private static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ExtraDeliveryGracePeriod = TimeSpan.FromSeconds(3);

    private readonly ServiceBusEmulatorFixture _emulator;

    public ConsumerWorkloadTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    [Fact]
    public async Task QueueConsumer_ShouldRecordEndToEndLatency_WhenMessageIsHandled()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<QueueConsumerApiProgram> queueConsumerApi = new(_emulator);
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using MetricCollector<double> latency = CreateLatencyCollector(queueConsumerApi.Services);
        using HttpClient senderClient = senderApi.CreateClient();

        using HttpResponseMessage response = await senderClient.PostAsync("/messages/queue", null, cancellationToken);
        await latency.WaitForMeasurementsAsync(1, DeliveryTimeout);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        CollectedMeasurement<double> measurement = Assert.Single(latency.GetMeasurementSnapshot());
        Assert.InRange(measurement.Value, 0, DeliveryTimeout.TotalMilliseconds);
        Assert.Equal("queue", measurement.Tags["consumer"]);
    }

    [Fact]
    public async Task TopicConsumer_ShouldRecordEndToEndLatency_WhenMessageIsHandled()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<TopicConsumerApiProgram> topicConsumerApi = new(_emulator);
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using MetricCollector<double> latency = CreateLatencyCollector(topicConsumerApi.Services);
        using HttpClient senderClient = senderApi.CreateClient();

        using HttpResponseMessage response = await senderClient.PostAsync("/messages/topic", null, cancellationToken);
        await latency.WaitForMeasurementsAsync(1, DeliveryTimeout);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        CollectedMeasurement<double> measurement = Assert.Single(latency.GetMeasurementSnapshot());
        Assert.InRange(measurement.Value, 0, DeliveryTimeout.TotalMilliseconds);
        Assert.Equal("topic", measurement.Tags["consumer"]);
    }

    [Fact]
    public async Task QueueConsumer_ShouldCountFailureOnEachDelivery_WhenFailureRateIsOne()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<QueueConsumerApiProgram> queueConsumerApi = new(
            _emulator,
            CreateAlwaysFailingWorkloadSettings()
        );
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using MetricCollector<long> failedMessages = CreateFailedMessagesCollector(queueConsumerApi.Services);
        using HttpClient senderClient = senderApi.CreateClient();

        using HttpResponseMessage response = await senderClient.PostAsync("/messages/queue", null, cancellationToken);
        await failedMessages.WaitForMeasurementsAsync(EmulatorMaxDeliveryCount, DeliveryTimeout);
        await Task.Delay(ExtraDeliveryGracePeriod, cancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        IReadOnlyList<CollectedMeasurement<long>> measurements = failedMessages.GetMeasurementSnapshot();
        Assert.Equal(EmulatorMaxDeliveryCount, measurements.Count);
        Assert.All(
            measurements,
            measurement =>
            {
                Assert.Equal(1, measurement.Value);
                Assert.Equal("queue", measurement.Tags["consumer"]);
            }
        );
    }

    [Fact]
    public async Task TopicConsumer_ShouldCountFailureOnEachDelivery_WhenFailureRateIsOne()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<TopicConsumerApiProgram> topicConsumerApi = new(
            _emulator,
            CreateAlwaysFailingWorkloadSettings()
        );
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using MetricCollector<long> failedMessages = CreateFailedMessagesCollector(topicConsumerApi.Services);
        using HttpClient senderClient = senderApi.CreateClient();

        using HttpResponseMessage response = await senderClient.PostAsync("/messages/topic", null, cancellationToken);
        await failedMessages.WaitForMeasurementsAsync(EmulatorMaxDeliveryCount, DeliveryTimeout);
        await Task.Delay(ExtraDeliveryGracePeriod, cancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        IReadOnlyList<CollectedMeasurement<long>> measurements = failedMessages.GetMeasurementSnapshot();
        Assert.Equal(EmulatorMaxDeliveryCount, measurements.Count);
        Assert.All(
            measurements,
            measurement =>
            {
                Assert.Equal(1, measurement.Value);
                Assert.Equal("topic", measurement.Tags["consumer"]);
            }
        );
    }

    [Theory]
    [InlineData("ProcessingDelayMilliseconds", "-1")]
    [InlineData("CpuWorkIterations", "-1")]
    [InlineData("AllocationBytesPerMessage", "-1")]
    [InlineData("FailureRate", "-0.1")]
    [InlineData("FailureRate", "1.1")]
    public void QueueConsumerApi_ShouldFailToStart_WhenWorkloadSettingIsOutOfRange(string key, string value)
    {
        using ServiceBusApiFactory<QueueConsumerApiProgram> queueConsumerApi = new(
            _emulator,
            new Dictionary<string, string?> { [$"ConsumerWorkload:{key}"] = value }
        );

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
            () => queueConsumerApi.Services
        );

        Assert.Contains(key, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ProcessingDelayMilliseconds", "-1")]
    [InlineData("CpuWorkIterations", "-1")]
    [InlineData("AllocationBytesPerMessage", "-1")]
    [InlineData("FailureRate", "-0.1")]
    [InlineData("FailureRate", "1.1")]
    public void TopicConsumerApi_ShouldFailToStart_WhenWorkloadSettingIsOutOfRange(string key, string value)
    {
        using ServiceBusApiFactory<TopicConsumerApiProgram> topicConsumerApi = new(
            _emulator,
            new Dictionary<string, string?> { [$"ConsumerWorkload:{key}"] = value }
        );

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
            () => topicConsumerApi.Services
        );

        Assert.Contains(key, exception.Message, StringComparison.Ordinal);
    }

    private static Dictionary<string, string?> CreateAlwaysFailingWorkloadSettings()
    {
        return new Dictionary<string, string?> { ["ConsumerWorkload:FailureRate"] = "1" };
    }

    private static MetricCollector<double> CreateLatencyCollector(IServiceProvider services)
    {
        return new MetricCollector<double>(
            services.GetRequiredService<IMeterFactory>(),
            MeterName,
            EndToEndLatencyInstrumentName
        );
    }

    private static MetricCollector<long> CreateFailedMessagesCollector(IServiceProvider services)
    {
        return new MetricCollector<long>(
            services.GetRequiredService<IMeterFactory>(),
            MeterName,
            FailedMessagesInstrumentName
        );
    }
}
