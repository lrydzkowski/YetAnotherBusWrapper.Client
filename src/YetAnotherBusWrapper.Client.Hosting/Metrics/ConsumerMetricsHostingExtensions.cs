using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace YetAnotherBusWrapper.Client.Hosting.Metrics;

public static class ConsumerMetricsHostingExtensions
{
    public static IHostApplicationBuilder AddConsumerMetrics(this IHostApplicationBuilder builder)
    {
        builder.Services.AddMetrics();
        builder.Services.TryAddSingleton<ConsumerMetrics>();

        return builder;
    }
}
