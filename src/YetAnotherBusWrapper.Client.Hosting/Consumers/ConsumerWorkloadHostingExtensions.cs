using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using YetAnotherBusWrapper.Client.Hosting.Metrics;

namespace YetAnotherBusWrapper.Client.Hosting.Consumers;

public static class ConsumerWorkloadHostingExtensions
{
    public static IHostApplicationBuilder AddConsumerWorkload(this IHostApplicationBuilder builder)
    {
        builder.AddConsumerMetrics();
        builder.Services.AddOptions<ConsumerWorkloadOptions>()
            .Bind(builder.Configuration.GetSection(ConsumerWorkloadOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.TryAddSingleton<ConsumerWorkload>();
        builder.Services.TryAddSingleton<ConsumerMessageProcessor>();

        return builder;
    }
}
