namespace YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

public sealed class MessageFactory
{
    private const char PaddingCharacter = 'x';

    private readonly TimeProvider _timeProvider;

    public MessageFactory(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public IReadOnlyList<TMessage> Create<TMessage>(
        int count,
        int payloadSizeBytes,
        Func<Guid, DateTimeOffset, string, TMessage> createMessage
    )
    {
        string payload = new(PaddingCharacter, payloadSizeBytes);
        List<TMessage> messages = new(count);
        for (int index = 0; index < count; index++)
        {
            messages.Add(createMessage(Guid.NewGuid(), _timeProvider.GetUtcNow(), payload));
        }

        return messages;
    }
}
