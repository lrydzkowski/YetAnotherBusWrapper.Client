using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

public sealed class SendMessagesRequest
{
    private const int MinCount = 1;
    private const int MaxCount = 100;
    private const int MinPayloadSizeBytes = 0;
    private const int MaxPayloadSizeBytes = 200_000;

    [Description("Number of messages to send.")]
    [Range(MinCount, MaxCount)]
    public int Count { get; init; } = 1;

    [Description("Size of the generated payload of each message, in bytes.")]
    [Range(MinPayloadSizeBytes, MaxPayloadSizeBytes)]
    public int PayloadSizeBytes { get; init; } = 1024;

    [Description("Send mode: 'single' sends messages one at a time, 'batch' sends them as one collection.")]
    [AllowedValues(SendModes.Single, SendModes.Batch)]
    public string Mode { get; init; } = SendModes.Single;
}
