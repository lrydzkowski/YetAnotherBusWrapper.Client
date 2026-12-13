using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;
using QueueConsumerApiProgram = YetAnotherBusWrapper.Client.QueueConsumerApi.Program;
using SenderApiProgram = YetAnotherBusWrapper.Client.SenderApi.Program;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.SendQueueMessage;

[Collection(EmulatorTestCollection.CollectionName)]
public class SendQueueMessageTests
{
    private const string MeterName = "YetAnotherBusWrapper.Client";
    private const string ReceivedMessagesInstrumentName = "yabw.client.consumer.messages.received";

    private static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ExtraDeliveryGracePeriod = TimeSpan.FromSeconds(2);

    private readonly ServiceBusEmulatorFixture _emulator;

    public SendQueueMessageTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    [Fact]
    public async Task SendQueueMessage_ShouldBeReceivedByQueueConsumerApi()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<QueueConsumerApiProgram> queueConsumerApi = new(_emulator);
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using MetricCollector<long> receivedMessages = new(
            queueConsumerApi.Services.GetRequiredService<IMeterFactory>(),
            MeterName,
            ReceivedMessagesInstrumentName
        );
        using HttpClient senderClient = senderApi.CreateClient();

        using HttpResponseMessage response = await senderClient.PostAsync("/messages/queue", null, cancellationToken);
        await receivedMessages.WaitForMeasurementsAsync(1, DeliveryTimeout);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        CollectedMeasurement<long> measurement = Assert.Single(receivedMessages.GetMeasurementSnapshot());
        Assert.Equal(1, measurement.Value);
        Assert.Equal("queue", measurement.Tags["consumer"]);
    }

    [Theory]
    [InlineData("single")]
    [InlineData("batch")]
    public async Task SendQueueMessage_ShouldDeliverRequestedCount_WhenSendModeIsGiven(string mode)
    {
        const int count = 5;
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<QueueConsumerApiProgram> queueConsumerApi = new(_emulator);
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using MetricCollector<long> receivedMessages = new(
            queueConsumerApi.Services.GetRequiredService<IMeterFactory>(),
            MeterName,
            ReceivedMessagesInstrumentName
        );
        using HttpClient senderClient = senderApi.CreateClient();

        using HttpResponseMessage response = await senderClient.PostAsJsonAsync(
            "/messages/queue",
            new { count, payloadSizeBytes = 2048, mode },
            cancellationToken
        );
        await receivedMessages.WaitForMeasurementsAsync(count, DeliveryTimeout);
        await Task.Delay(ExtraDeliveryGracePeriod, cancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        Assert.Equal("Sent", body.GetProperty("status").GetString());
        string?[] messageIds = body.GetProperty("messageIds").EnumerateArray().Select(id => id.GetString()).ToArray();
        Assert.Equal(count, messageIds.Distinct().Count());
        Assert.All(messageIds, id => Assert.False(string.IsNullOrEmpty(id)));
        Assert.Equal(count, receivedMessages.GetMeasurementSnapshot().Sum(measurement => measurement.Value));
    }

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task SendQueueMessage_ShouldReturnServerErrorProblem_WhenSendFails(string bestEffort)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(
            _emulator,
            new Dictionary<string, string?>
            {
                ["ServiceBus:Queue:QueueName"] = "sbq-missing",
                ["ServiceBus:Queue:BestEffort"] = bestEffort
            }
        );
        using HttpClient senderClient = senderApi.CreateClient();

        using HttpResponseMessage response = await senderClient.PostAsJsonAsync(
            "/messages/queue",
            new { count = 1 },
            cancellationToken
        );

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
