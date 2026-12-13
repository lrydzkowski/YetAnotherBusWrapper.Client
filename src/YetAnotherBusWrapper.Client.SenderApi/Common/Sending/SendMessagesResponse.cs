using System.Text.Json.Serialization;
using YetAnotherBusWrapper.Abstractions;

namespace YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

public sealed record SendMessagesResponse(
    [property: JsonConverter(typeof(JsonStringEnumConverter<SendStatus>))] SendStatus Status,
    IReadOnlyList<string> MessageIds
);
