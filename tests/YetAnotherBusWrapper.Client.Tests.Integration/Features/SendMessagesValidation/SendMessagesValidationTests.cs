using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;
using SenderApiProgram = YetAnotherBusWrapper.Client.SenderApi.Program;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.SendMessagesValidation;

[Collection(EmulatorTestCollection.CollectionName)]
public class SendMessagesValidationTests
{
    private const string ProblemJsonMediaType = "application/problem+json";

    private readonly ServiceBusEmulatorFixture _emulator;

    public SendMessagesValidationTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    public static TheoryData<string, string, string> InvalidRequests()
    {
        TheoryData<string, string, string> data = [];
        string[] endpoints = ["/messages/queue", "/messages/topic"];
        foreach (string endpoint in endpoints)
        {
            data.Add(endpoint, """{ "count": 0 }""", "count");
            data.Add(endpoint, """{ "count": 101 }""", "count");
            data.Add(endpoint, """{ "payloadSizeBytes": -1 }""", "payloadSizeBytes");
            data.Add(endpoint, """{ "payloadSizeBytes": 200001 }""", "payloadSizeBytes");
            data.Add(endpoint, """{ "mode": "parallel" }""", "mode");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task SendMessages_ShouldReturnValidationProblem_WhenRequestIsInvalid(
        string endpoint,
        string requestBody,
        string invalidField
    )
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using HttpClient senderClient = senderApi.CreateClient();
        using StringContent content = new(requestBody, Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await senderClient.PostAsync(endpoint, content, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ProblemJsonMediaType, response.Content.Headers.ContentType?.MediaType);
        JsonObject? problem = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken);
        JsonObject errors = Assert.IsType<JsonObject>(problem?["errors"]);
        Assert.Contains(
            errors,
            error => string.Equals(error.Key, invalidField, StringComparison.OrdinalIgnoreCase)
        );
    }
}
