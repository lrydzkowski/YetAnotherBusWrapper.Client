using YetAnotherBusWrapper.Abstractions;
using YetAnotherBusWrapper.Client.Contracts;
using YetAnotherBusWrapper.Client.Hosting.Consumers;

namespace YetAnotherBusWrapper.Client.QueueConsumerApi.Features.ConsumeQueueMessage;

public sealed class QueueTestMessageConsumer : IMessageConsumer<QueueTestMessage>
{
    private const string ConsumerName = "queue";

    private readonly ConsumerMessageProcessor _processor;

    public QueueTestMessageConsumer(ConsumerMessageProcessor processor)
    {
        _processor = processor;
    }

    public Task ConsumeAsync(QueueTestMessage message, MessageContext context, CancellationToken cancellationToken)
    {
        return _processor.ProcessAsync(ConsumerName, message.SentAt, cancellationToken);
    }
}
