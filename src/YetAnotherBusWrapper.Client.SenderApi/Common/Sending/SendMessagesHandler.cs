using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using YetAnotherBusWrapper.Abstractions;

namespace YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

public static class SendMessagesHandler
{
    private const string SendFailedTitle = "Sending messages failed.";
    private const string MessageIdsExtensionName = "messageIds";

    public static async Task<Results<Accepted<SendMessagesResponse>, ProblemHttpResult>> HandleAsync<TMessage>(
        SendMessagesRequest? request,
        HttpContext httpContext,
        IMessageSender<TMessage> sender,
        MessageFactory messageFactory,
        Func<Guid, DateTimeOffset, string, TMessage> createMessage,
        CancellationToken cancellationToken
    )
    {
        SendMessagesRequest effectiveRequest = request ?? new SendMessagesRequest();
        SendModeTelemetry.TagRequest(httpContext, effectiveRequest.Mode);
        IReadOnlyList<TMessage> messages = messageFactory.Create(
            effectiveRequest.Count,
            effectiveRequest.PayloadSizeBytes,
            createMessage
        );
        SendResult result = await MessageDispatcher.SendAsync(
            sender,
            messages,
            effectiveRequest.Mode,
            cancellationToken
        );

        return ToHttpResult(result, messages.Count);
    }

    private static Results<Accepted<SendMessagesResponse>, ProblemHttpResult> ToHttpResult(
        SendResult result,
        int requestedCount
    )
    {
        if (result.Status == SendStatus.Failed)
        {
            return TypedResults.Problem(
                detail: $"The library reported a failed send after sending {result.MessageIds.Count} of {requestedCount} messages.",
                statusCode: StatusCodes.Status500InternalServerError,
                title: SendFailedTitle,
                extensions: new Dictionary<string, object?> { [MessageIdsExtensionName] = result.MessageIds }
            );
        }

        return TypedResults.Accepted((string?)null, new SendMessagesResponse(result.Status, result.MessageIds));
    }
}
