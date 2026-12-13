using Microsoft.AspNetCore.Builder;
using YetAnotherBusWrapper.Client.Contracts;
using YetAnotherBusWrapper.Client.Hosting;
using YetAnotherBusWrapper.Client.Hosting.Consumers;
using YetAnotherBusWrapper.Client.Hosting.Security;
using YetAnotherBusWrapper.Client.Hosting.ServiceBus;
using YetAnotherBusWrapper.Client.Hosting.Telemetry;
using YetAnotherBusWrapper.Client.TopicConsumerApi.Features.ConsumeTopicMessage;

namespace YetAnotherBusWrapper.Client.TopicConsumerApi;

public class Program
{
    public const string CloudRoleName = "topic-consumer-api";

    public static void Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.AddTelemetry(CloudRoleName);
        builder.AddApiKeyProtection();
        builder.AddHealthAndDiagnostics();
        builder.AddConsumerWorkload();
        builder.AddTopicConsumer<TopicTestMessageConsumer, TopicTestMessage>();

        WebApplication app = builder.Build();
        app.MapHealthAndDiagnosticsEndpoints();
        app.Run();
    }
}
