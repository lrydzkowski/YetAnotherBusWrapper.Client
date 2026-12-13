using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using YetAnotherBusWrapper.Client.Hosting.Security;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;
using SenderApiProgram = YetAnotherBusWrapper.Client.SenderApi.Program;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.SenderApiKey;

[Collection(EmulatorTestCollection.CollectionName)]
public class SenderApiKeyTests
{
    private const string ConfiguredApiKey = ServiceBusApiFactory<SenderApiProgram>.ApiKey;

    private readonly ServiceBusEmulatorFixture _emulator;

    public SenderApiKeyTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    public static TheoryData<string, string?> RejectedKeys()
    {
        TheoryData<string, string?> data = [];
        string[] endpoints = ["/messages/queue", "/messages/topic"];
        foreach (string endpoint in endpoints)
        {
            data.Add(endpoint, null);
            data.Add(endpoint, "");
            data.Add(endpoint, "wrong-api-key");
            data.Add(endpoint, ConfiguredApiKey + "x");
            data.Add(endpoint, ConfiguredApiKey.ToUpperInvariant());
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(RejectedKeys))]
    public async Task SendMessages_ShouldReturnUnauthorized_WhenApiKeyIsMissingOrWrong(string endpoint, string? apiKey)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using HttpClient senderClient = senderApi.CreateClientWithApiKey(apiKey);

        using HttpResponseMessage response = await senderClient.PostAsJsonAsync(
            endpoint,
            new { count = 1 },
            cancellationToken
        );

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/messages/queue")]
    [InlineData("/messages/topic")]
    public async Task SendMessages_ShouldAccept_WhenApiKeyIsCorrect(string endpoint)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using HttpClient senderClient = senderApi.CreateClientWithApiKey(ConfiguredApiKey);

        using HttpResponseMessage response = await senderClient.PostAsJsonAsync(
            endpoint,
            new { count = 1 },
            cancellationToken
        );

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SenderApi_ShouldFailToStart_WhenApiKeyIsNotConfigured(string? apiKey)
    {
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(
            _emulator,
            new Dictionary<string, string?> { [ApiKeyOptions.ConfigurationKey] = apiKey }
        );

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
            () => senderApi.CreateClient()
        );

        Assert.Contains($"'{ApiKeyOptions.ConfigurationKey}' is required", exception.Message);
    }
}
