using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

public static class SendingEndpointExtensions
{
    private const string MessagesTag = "Messages";

    public static RouteHandlerBuilder WithSendMessagesMetadata(this RouteHandlerBuilder endpoint)
    {
        return endpoint
            .WithTags(MessagesTag)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status500InternalServerError);
    }
}
