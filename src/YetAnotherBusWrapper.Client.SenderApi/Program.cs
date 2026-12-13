using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using YetAnotherBusWrapper.Client.Contracts;
using YetAnotherBusWrapper.Client.Hosting;
using YetAnotherBusWrapper.Client.Hosting.Security;
using YetAnotherBusWrapper.Client.Hosting.ServiceBus;
using YetAnotherBusWrapper.Client.Hosting.Telemetry;
using YetAnotherBusWrapper.Client.SenderApi.Common.Sending;
using YetAnotherBusWrapper.Client.SenderApi.Features.SendQueueMessage;
using YetAnotherBusWrapper.Client.SenderApi.Features.SendTopicMessage;

namespace YetAnotherBusWrapper.Client.SenderApi;

public class Program
{
    public const string CloudRoleName = "sender-api";

    public static void Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.AddTelemetry(CloudRoleName);
        builder.Services.AddOpenApi();
        builder.AddApiKeyProtection();
        builder.AddHealthAndDiagnostics();
        builder.AddMessageSending();
        builder.AddQueueSender<QueueTestMessage>();
        builder.AddTopicSender<TopicTestMessage>();

        WebApplication app = builder.Build();
        app.UseMessageSending();
        app.MapOpenApi();
        app.MapHealthAndDiagnosticsEndpoints();
        app.MapSendQueueMessageEndpoint();
        app.MapSendTopicMessageEndpoint();
        app.Run();
    }
}
