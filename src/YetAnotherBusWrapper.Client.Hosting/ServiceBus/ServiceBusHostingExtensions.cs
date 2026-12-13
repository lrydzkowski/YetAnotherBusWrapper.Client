using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using YetAnotherBusWrapper.Abstractions;
using YetAnotherBusWrapper.Options;

namespace YetAnotherBusWrapper.Client.Hosting.ServiceBus;

public static class ServiceBusHostingExtensions
{
    private const string ServiceBusSectionName = "ServiceBus";
    private const string QueueSectionName = "ServiceBus:Queue";
    private const string TopicSectionName = "ServiceBus:Topic";
    private const string SubscriptionSectionName = "ServiceBus:Subscription";
    private const string LogicalNameKey = "LogicalName";
    private const int DefaultMaxConcurrentCalls = 16;
    private const int DefaultPrefetchCount = 0;

    public static IHostApplicationBuilder AddQueueSender<TMessage>(this IHostApplicationBuilder builder)
    {
        builder.Services.AddYetAnotherBusWrapper(bus => bus.AddConfiguredQueue<TMessage>(builder.Configuration));

        return builder;
    }

    public static IHostApplicationBuilder AddQueueConsumer<TConsumer, TMessage>(this IHostApplicationBuilder builder)
        where TConsumer : class, IMessageConsumer<TMessage>
    {
        builder.Services.AddYetAnotherBusWrapper(
            bus =>
            {
                bus.AddConfiguredQueue<TMessage>(builder.Configuration);
                bus.AddConfiguredQueueConsumer<TConsumer, TMessage>(builder.Configuration);
            }
        );

        return builder;
    }

    public static IHostApplicationBuilder AddTopicSender<TMessage>(this IHostApplicationBuilder builder)
    {
        builder.Services.AddYetAnotherBusWrapper(bus => bus.AddConfiguredTopic<TMessage>(builder.Configuration));

        return builder;
    }

    public static IHostApplicationBuilder AddTopicConsumer<TConsumer, TMessage>(this IHostApplicationBuilder builder)
        where TConsumer : class, IMessageConsumer<TMessage>
    {
        builder.Services.AddYetAnotherBusWrapper(
            bus =>
            {
                bus.AddConfiguredTopic<TMessage>(builder.Configuration);
                bus.AddConfiguredTopicConsumer<TConsumer, TMessage>(builder.Configuration);
            }
        );

        return builder;
    }

    private static void AddConfiguredQueue<TMessage>(
        this YetAnotherBusWrapperBuilder bus,
        IConfiguration configuration
    )
    {
        IConfigurationSection queueSection = configuration.GetSection(QueueSectionName);
        string logicalName = GetRequiredValue(queueSection, LogicalNameKey);
        bus.AddQueue<TMessage>(logicalName)
            .Bind(configuration.GetSection(ServiceBusSectionName))
            .Bind(queueSection);
    }

    private static void AddConfiguredTopic<TMessage>(
        this YetAnotherBusWrapperBuilder bus,
        IConfiguration configuration
    )
    {
        IConfigurationSection topicSection = configuration.GetSection(TopicSectionName);
        string logicalName = GetRequiredValue(topicSection, LogicalNameKey);
        bus.AddTopic<TMessage>(logicalName)
            .Bind(configuration.GetSection(ServiceBusSectionName))
            .Bind(topicSection);
    }

    private static void AddConfiguredQueueConsumer<TConsumer, TMessage>(
        this YetAnotherBusWrapperBuilder bus,
        IConfiguration configuration
    )
        where TConsumer : class, IMessageConsumer<TMessage>
    {
        bus.AddQueueConsumer<TConsumer, TMessage>()
            .Configure(ApplyDefaultProcessingSettings)
            .Bind(configuration.GetSection(QueueSectionName));
    }

    private static void AddConfiguredTopicConsumer<TConsumer, TMessage>(
        this YetAnotherBusWrapperBuilder bus,
        IConfiguration configuration
    )
        where TConsumer : class, IMessageConsumer<TMessage>
    {
        IConfigurationSection subscriptionSection = configuration.GetSection(SubscriptionSectionName);
        string logicalName = GetRequiredValue(subscriptionSection, LogicalNameKey);
        bus.AddTopicConsumer<TConsumer, TMessage>(logicalName)
            .Configure(ApplyDefaultProcessingSettings)
            .Bind(subscriptionSection);
    }

    private static void ApplyDefaultProcessingSettings(QueueConsumerOptions options)
    {
        options.MaxConcurrentCalls = DefaultMaxConcurrentCalls;
        options.PrefetchCount = DefaultPrefetchCount;
    }

    private static void ApplyDefaultProcessingSettings(SubscriptionOptions options)
    {
        options.MaxConcurrentCalls = DefaultMaxConcurrentCalls;
        options.PrefetchCount = DefaultPrefetchCount;
    }

    private static string GetRequiredValue(IConfigurationSection section, string key)
    {
        string? value = section[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Configuration value '{section.Path}:{key}' is required.");
        }

        return value;
    }
}
