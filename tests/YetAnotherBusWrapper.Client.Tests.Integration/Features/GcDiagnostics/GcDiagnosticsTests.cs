using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using YetAnotherBusWrapper.Client.Hosting.Diagnostics;
using YetAnotherBusWrapper.Client.Hosting.Security;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;
using SenderApiProgram = YetAnotherBusWrapper.Client.SenderApi.Program;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.GcDiagnostics;

[Collection(EmulatorTestCollection.CollectionName)]
public class GcDiagnosticsTests
{
    private const string GcPath = "/diagnostics/gc";
    private const string ConfiguredApiKey = ServiceBusApiFactory<SenderApiProgram>.ApiKey;

    private readonly ServiceBusEmulatorFixture _emulator;

    public GcDiagnosticsTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    public static TheoryData<string> Applications()
    {
        return [.. TestApplication.All];
    }

    public static TheoryData<string, string?> RejectedKeys()
    {
        TheoryData<string, string?> data = [];
        foreach (string application in TestApplication.All)
        {
            data.Add(application, null);
            data.Add(application, "wrong-api-key");
        }

        return data;
    }

    public static TheoryData<string, string?> ConsumerApplicationsWithMissingKeys()
    {
        TheoryData<string, string?> data = [];
        foreach (string application in new[] { TestApplication.QueueConsumerApi, TestApplication.TopicConsumerApi })
        {
            data.Add(application, null);
            data.Add(application, "");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Applications))]
    public async Task ForceGc_ShouldCollectAndReportHeapStatistics_WhenApiKeyIsCorrect(string application)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using IServiceBusApi api = TestApplication.Create(application, _emulator);
        using HttpClient client = api.CreateClientWithApiKey(ConfiguredApiKey);

        using HttpResponseMessage response = await client.PostAsync(GcPath, null, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        GarbageCollectionReport? report = await response.Content.ReadFromJsonAsync<GarbageCollectionReport>(
            cancellationToken
        );
        Assert.NotNull(report);
        AssertPopulated(report.Before);
        AssertPopulated(report.After);
        Assert.True(report.After.Gen0Collections > report.Before.Gen0Collections);
        Assert.True(report.After.Gen1Collections > report.Before.Gen1Collections);
        Assert.True(report.After.Gen2Collections > report.Before.Gen2Collections);
    }

    [Theory]
    [MemberData(nameof(RejectedKeys))]
    public async Task ForceGc_ShouldReturnUnauthorized_WhenApiKeyIsMissingOrWrong(string application, string? apiKey)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using IServiceBusApi api = TestApplication.Create(application, _emulator);
        using HttpClient client = api.CreateClientWithApiKey(apiKey);

        using HttpResponseMessage response = await client.PostAsync(GcPath, null, cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(ConsumerApplicationsWithMissingKeys))]
    public async Task ConsumerApi_ShouldFailToStart_WhenApiKeyIsNotConfigured(string application, string? apiKey)
    {
        await using IServiceBusApi api = TestApplication.Create(
            application,
            _emulator,
            new Dictionary<string, string?> { [ApiKeyOptions.ConfigurationKey] = apiKey }
        );

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => api.CreateClient());

        Assert.Contains($"'{ApiKeyOptions.ConfigurationKey}' is required", exception.Message);
    }

    private static void AssertPopulated(HeapStatistics statistics)
    {
        Assert.True(statistics.TotalHeapBytes > 0);
        Assert.True(statistics.WorkingSetBytes > 0);
        Assert.True(statistics.Gen2SizeBytes >= 0);
        Assert.True(statistics.LargeObjectHeapSizeBytes >= 0);
    }
}
