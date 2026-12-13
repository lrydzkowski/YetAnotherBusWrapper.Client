using System.Net.Http.Json;
using System.Text.Json.Nodes;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;
using SenderApiProgram = YetAnotherBusWrapper.Client.SenderApi.Program;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.SenderOpenApi;

[Collection(EmulatorTestCollection.CollectionName)]
public class SenderOpenApiTests
{
    private readonly ServiceBusEmulatorFixture _emulator;

    public SenderOpenApiTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    [Theory]
    [InlineData("/messages/queue")]
    [InlineData("/messages/topic")]
    public async Task OpenApiDocument_ShouldDescribeSendEndpoint(string endpoint)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using HttpClient senderClient = senderApi.CreateClient();

        JsonObject? document = await senderClient.GetFromJsonAsync<JsonObject>("/openapi/v1.json", cancellationToken);

        JsonObject operation = Assert.IsType<JsonObject>(document?["paths"]?[endpoint]?["post"]);
        Assert.False(string.IsNullOrWhiteSpace(operation["summary"]?.GetValue<string>()));
        Assert.NotNull(operation["requestBody"]?["content"]?["application/json"]);
        JsonObject responses = Assert.IsType<JsonObject>(operation["responses"]);
        Assert.Equal(["202", "400", "401", "500"], responses.Select(response => response.Key).Order());
        JsonObject requestProperties = Assert.IsType<JsonObject>(
            document?["components"]?["schemas"]?["SendMessagesRequest"]?["properties"]
        );
        Assert.Equal(["count", "mode", "payloadSizeBytes"], requestProperties.Select(property => property.Key).Order());
    }
}
