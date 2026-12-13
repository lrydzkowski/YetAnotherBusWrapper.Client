using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.HealthEndpoints;

[Collection(EmulatorTestCollection.CollectionName)]
public class HealthEndpointsTests
{
    private const string LivenessPath = "/health/live";
    private const string ReadinessPath = "/health/ready";
    private const string QueueCheckName = "yetanotherbuswrapper-queue-load-test-queue";
    private const string TopicCheckName = "yetanotherbuswrapper-topic-load-test-topic";
    private const string SubscriptionCheckName = "yetanotherbuswrapper-subscription-load-test-topic/load-test-subscription";

    private readonly ServiceBusEmulatorFixture _emulator;

    public HealthEndpointsTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    public static TheoryData<string> Applications()
    {
        return [.. TestApplication.All];
    }

    public static TheoryData<string, string[]> ApplicationsWithReadinessChecks()
    {
        return new TheoryData<string, string[]>
        {
            { TestApplication.SenderApi, [QueueCheckName, TopicCheckName] },
            { TestApplication.QueueConsumerApi, [QueueCheckName] },
            { TestApplication.TopicConsumerApi, [SubscriptionCheckName, TopicCheckName] }
        };
    }

    [Theory]
    [MemberData(nameof(Applications))]
    public async Task Liveness_ShouldReturnHealthyWithoutChecks(string application)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using IServiceBusApi api = TestApplication.Create(application, _emulator);
        using HttpClient client = api.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(LivenessPath, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonObject report = await ReadReportAsync(response, cancellationToken);
        Assert.Equal("Healthy", report["status"]?.GetValue<string>());
        Assert.Empty(Assert.IsType<JsonArray>(report["checks"]));
    }

    [Theory]
    [MemberData(nameof(ApplicationsWithReadinessChecks))]
    public async Task Readiness_ShouldRunLibraryHealthChecksForRegisteredEntities(
        string application,
        string[] expectedCheckNames
    )
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using IServiceBusApi api = TestApplication.Create(application, _emulator);
        using HttpClient client = api.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(ReadinessPath, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonObject report = await ReadReportAsync(response, cancellationToken);
        Assert.Equal("Healthy", report["status"]?.GetValue<string>());
        JsonArray checks = Assert.IsType<JsonArray>(report["checks"]);
        Assert.Equal(expectedCheckNames, checks.Select(check => check?["name"]?.GetValue<string>()).Order());
        Assert.All(checks, check => Assert.Equal("Healthy", check?["status"]?.GetValue<string>()));
    }

    [Fact]
    public async Task Readiness_ShouldReturnServiceUnavailable_WhenEntityDoesNotExist()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using IServiceBusApi api = TestApplication.Create(
            TestApplication.SenderApi,
            _emulator,
            new Dictionary<string, string?> { ["ServiceBus:Topic:TopicName"] = "sbt-missing" }
        );
        using HttpClient client = api.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(ReadinessPath, cancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        JsonObject report = await ReadReportAsync(response, cancellationToken);
        Assert.Equal("Unhealthy", report["status"]?.GetValue<string>());
        JsonArray checks = Assert.IsType<JsonArray>(report["checks"]);
        JsonNode? topicCheck = Assert.Single(checks, check => check?["name"]?.GetValue<string>() == TopicCheckName);
        Assert.Equal("Unhealthy", topicCheck?["status"]?.GetValue<string>());
        Assert.Contains("sbt-missing", topicCheck?["description"]?.GetValue<string>());
    }

    [Fact]
    public async Task Liveness_ShouldReturnHealthy_WhenEntityDoesNotExist()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using IServiceBusApi api = TestApplication.Create(
            TestApplication.SenderApi,
            _emulator,
            new Dictionary<string, string?> { ["ServiceBus:Topic:TopicName"] = "sbt-missing" }
        );
        using HttpClient client = api.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(LivenessPath, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<JsonObject> ReadReportAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        JsonObject? report = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken);

        return Assert.IsType<JsonObject>(report);
    }
}
