using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using YetAnotherBusWrapper.Abstractions;
using YetAnotherBusWrapper.Client.Contracts;
using YetAnotherBusWrapper.Client.Hosting.Security;
using YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

namespace YetAnotherBusWrapper.Client.SenderApi.Features.SendTopicMessage;

public static class SendTopicMessageEndpoint
{
    public static IEndpointRouteBuilder MapSendTopicMessageEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/messages/topic", HandleAsync)
            .WithName("SendTopicMessage")
            .WithSummary("Sends messages to the topic.")
            .WithDescription(
                "Sends count messages with a generated payload of payloadSizeBytes to the topic, one at a time or as one collection depending on mode."
            )
            .WithSendMessagesMetadata()
            .RequireApiKey();

        return endpoints;
    }

    private static Task<Results<Accepted<SendMessagesResponse>, ProblemHttpResult>> HandleAsync(
        SendMessagesRequest? request,
        HttpContext httpContext,
        IMessageSender<TopicTestMessage> sender,
        MessageFactory messageFactory,
        CancellationToken cancellationToken
    )
    {
        return SendMessagesHandler.HandleAsync(
            request,
            httpContext,
            sender,
            messageFactory,
            (id, sentAt, payload) => new TopicTestMessage(id, sentAt, payload),
            cancellationToken
        );
    }
}
