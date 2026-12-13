namespace YetAnotherBusWrapper.Client.Contracts;

public sealed record TopicTestMessage(Guid Id, DateTimeOffset SentAt, string Payload);
