using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using YetAnotherBusWrapper.Abstractions;
using YetAnotherBusWrapper.Client.Contracts;
using YetAnotherBusWrapper.Client.Hosting.Security;
using YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

namespace YetAnotherBusWrapper.Client.SenderApi.Features.SendQueueMessage;

public static class SendQueueMessageEndpoint
{
    public static IEndpointRouteBuilder MapSendQueueMessageEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/messages/queue", HandleAsync)
            .WithName("SendQueueMessage")
            .WithSummary("Sends messages to the queue.")
            .WithDescription(
                "Sends count messages with a generated payload of payloadSizeBytes to the queue, one at a time or as one collection depending on mode."
            )
            .WithSendMessagesMetadata()
            .RequireApiKey();

        return endpoints;
    }

    private static Task<Results<Accepted<SendMessagesResponse>, ProblemHttpResult>> HandleAsync(
        SendMessagesRequest? request,
        HttpContext httpContext,
        IMessageSender<QueueTestMessage> sender,
        MessageFactory messageFactory,
        CancellationToken cancellationToken
    )
    {
        return SendMessagesHandler.HandleAsync(
            request,
            httpContext,
            sender,
            messageFactory,
            (id, sentAt, payload) => new QueueTestMessage(id, sentAt, payload),
            cancellationToken
        );
    }
}
