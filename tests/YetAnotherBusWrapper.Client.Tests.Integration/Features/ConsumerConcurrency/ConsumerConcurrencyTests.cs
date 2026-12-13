using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;
using YetAnotherBusWrapper.Options;
using QueueConsumerApiProgram = YetAnotherBusWrapper.Client.QueueConsumerApi.Program;
using TopicConsumerApiProgram = YetAnotherBusWrapper.Client.TopicConsumerApi.Program;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.ConsumerConcurrency;

[Collection(EmulatorTestCollection.CollectionName)]
public class ConsumerConcurrencyTests
{
    private const string QueueLogicalName = "load-test-queue";
    private const string SubscriptionLogicalEntityName = "load-test-topic/load-test-subscription";

    private readonly ServiceBusEmulatorFixture _emulator;

    public ConsumerConcurrencyTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    [Fact]
    public async Task QueueConsumerApi_ShouldUseDefaultConcurrency_WhenNotConfigured()
    {
        await using ServiceBusApiFactory<QueueConsumerApiProgram> queueConsumerApi = new(_emulator);

        QueueConsumerOptions options = queueConsumerApi.Services
            .GetRequiredService<IOptionsMonitor<QueueConsumerOptions>>()
            .Get(QueueLogicalName);

        Assert.Equal(16, options.MaxConcurrentCalls);
        Assert.Equal(0, options.PrefetchCount);
    }

    [Fact]
    public async Task QueueConsumerApi_ShouldBindConcurrency_WhenConfigured()
    {
        await using ServiceBusApiFactory<QueueConsumerApiProgram> queueConsumerApi = new(
            _emulator,
            new Dictionary<string, string?>
            {
                ["ServiceBus:Queue:MaxConcurrentCalls"] = "4",
                ["ServiceBus:Queue:PrefetchCount"] = "8"
            }
        );

        QueueConsumerOptions options = queueConsumerApi.Services
            .GetRequiredService<IOptionsMonitor<QueueConsumerOptions>>()
            .Get(QueueLogicalName);

        Assert.Equal(4, options.MaxConcurrentCalls);
        Assert.Equal(8, options.PrefetchCount);
    }

    [Fact]
    public async Task TopicConsumerApi_ShouldUseDefaultConcurrency_WhenNotConfigured()
    {
        await using ServiceBusApiFactory<TopicConsumerApiProgram> topicConsumerApi = new(_emulator);

        SubscriptionOptions options = topicConsumerApi.Services
            .GetRequiredService<IOptionsMonitor<SubscriptionOptions>>()
            .Get(SubscriptionLogicalEntityName);

        Assert.Equal(16, options.MaxConcurrentCalls);
        Assert.Equal(0, options.PrefetchCount);
    }

    [Fact]
    public async Task TopicConsumerApi_ShouldBindConcurrency_WhenConfigured()
    {
        await using ServiceBusApiFactory<TopicConsumerApiProgram> topicConsumerApi = new(
            _emulator,
            new Dictionary<string, string?>
            {
                ["ServiceBus:Subscription:MaxConcurrentCalls"] = "4",
                ["ServiceBus:Subscription:PrefetchCount"] = "8"
            }
        );

        SubscriptionOptions options = topicConsumerApi.Services
            .GetRequiredService<IOptionsMonitor<SubscriptionOptions>>()
            .Get(SubscriptionLogicalEntityName);

        Assert.Equal(4, options.MaxConcurrentCalls);
        Assert.Equal(8, options.PrefetchCount);
    }
}
