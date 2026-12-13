using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

public static class MessageSendingHostingExtensions
{
    public static IHostApplicationBuilder AddMessageSending(this IHostApplicationBuilder builder)
    {
        builder.Services.AddProblemDetails();
        builder.Services.AddValidation();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.TryAddSingleton<MessageFactory>();

        return builder;
    }

    public static IApplicationBuilder UseMessageSending(this IApplicationBuilder app)
    {
        app.UseExceptionHandler();

        return app;
    }
}
