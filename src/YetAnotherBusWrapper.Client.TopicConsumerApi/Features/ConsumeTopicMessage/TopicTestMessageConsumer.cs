using YetAnotherBusWrapper.Abstractions;
using YetAnotherBusWrapper.Client.Contracts;
using YetAnotherBusWrapper.Client.Hosting.Consumers;

namespace YetAnotherBusWrapper.Client.TopicConsumerApi.Features.ConsumeTopicMessage;

public sealed class TopicTestMessageConsumer : IMessageConsumer<TopicTestMessage>
{
    private const string ConsumerName = "topic";

    private readonly ConsumerMessageProcessor _processor;

    public TopicTestMessageConsumer(ConsumerMessageProcessor processor)
    {
        _processor = processor;
    }

    public Task ConsumeAsync(TopicTestMessage message, MessageContext context, CancellationToken cancellationToken)
    {
        return _processor.ProcessAsync(ConsumerName, message.SentAt, cancellationToken);
    }
}
