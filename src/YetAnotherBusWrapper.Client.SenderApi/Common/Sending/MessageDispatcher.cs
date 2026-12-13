using YetAnotherBusWrapper.Abstractions;

namespace YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

public static class MessageDispatcher
{
    public static Task<SendResult> SendAsync<TMessage>(
        IMessageSender<TMessage> sender,
        IReadOnlyList<TMessage> messages,
        string mode,
        CancellationToken cancellationToken
    )
    {
        return mode switch
        {
            SendModes.Single => SendOneByOneAsync(sender, messages, cancellationToken),
            SendModes.Batch => sender.SendAsync(messages, cancellationToken: cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown send mode.")
        };
    }

    private static async Task<SendResult> SendOneByOneAsync<TMessage>(
        IMessageSender<TMessage> sender,
        IReadOnlyList<TMessage> messages,
        CancellationToken cancellationToken
    )
    {
        List<string> messageIds = [];
        SendStatus status = SendStatus.Skipped;
        foreach (TMessage message in messages)
        {
            SendResult result = await sender.SendAsync(message, cancellationToken: cancellationToken);
            messageIds.AddRange(result.MessageIds);
            if (result.Status == SendStatus.Failed)
            {
                return new SendResult(SendStatus.Failed, messageIds);
            }

            if (result.Status == SendStatus.Sent)
            {
                status = SendStatus.Sent;
            }
        }

        return new SendResult(status, messageIds);
    }
}
