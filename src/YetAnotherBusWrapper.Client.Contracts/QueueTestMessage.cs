namespace YetAnotherBusWrapper.Client.Contracts;

public sealed record QueueTestMessage(Guid Id, DateTimeOffset SentAt, string Payload);
