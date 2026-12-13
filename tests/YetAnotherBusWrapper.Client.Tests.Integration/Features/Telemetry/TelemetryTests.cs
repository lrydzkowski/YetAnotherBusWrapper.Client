using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.Telemetry;

[Collection(EmulatorTestCollection.CollectionName)]
public class TelemetryTests
{
    private const string ConnectionStringKey = "APPLICATIONINSIGHTS_CONNECTION_STRING";
    private const string TraceSamplingRatioKey = "Telemetry:TraceSamplingRatio";
    private const string ConnectionString =
        "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:9/;LiveEndpoint=http://127.0.0.1:9/";
    private const string ServiceNameAttribute = "service.name";
    private const string ServiceInstanceIdAttribute = "service.instance.id";
    private const string AzureSdkActivitySourceSwitchName = "Azure.Experimental.EnableActivitySource";
    private const string LibraryLogCategory = "YetAnotherBusWrapper";

    private static readonly string OpenTelemetryLoggerProviderName = typeof(OpenTelemetryLoggerProvider).FullName!;

    private readonly ServiceBusEmulatorFixture _emulator;

    public TelemetryTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    public static TheoryData<string> Applications()
    {
        return [.. TestApplication.All];
    }

    public static TheoryData<string, string> ApplicationsWithCloudRoleNames()
    {
        return new TheoryData<string, string>
        {
            { TestApplication.SenderApi, "sender-api" },
            { TestApplication.QueueConsumerApi, "queue-consumer-api" },
            { TestApplication.TopicConsumerApi, "topic-consumer-api" }
        };
    }

    [Theory]
    [MemberData(nameof(Applications))]
    public async Task Telemetry_ShouldNotRegisterProviders_WhenConnectionStringIsMissing(string application)
    {
        await using IServiceBusApi api = TestApplication.Create(application, _emulator);

        Assert.Null(api.Services.GetService<TracerProvider>());
        Assert.Null(api.Services.GetService<MeterProvider>());
        Assert.Null(api.Services.GetService<LoggerProvider>());
    }

    [Theory]
    [MemberData(nameof(ApplicationsWithCloudRoleNames))]
    public async Task Telemetry_ShouldSetCloudRoleName_WhenConnectionStringIsConfigured(
        string application,
        string expectedCloudRoleName
    )
    {
        await using IServiceBusApi api = CreateWithTelemetry(application);

        TracerProvider tracerProvider = api.Services.GetRequiredService<TracerProvider>();
        MeterProvider meterProvider = api.Services.GetRequiredService<MeterProvider>();
        Assert.Equal(expectedCloudRoleName, GetServiceName(tracerProvider));
        Assert.Equal(expectedCloudRoleName, GetServiceName(meterProvider));
    }

    [Fact]
    public async Task Telemetry_ShouldNotGenerateRandomServiceInstanceId()
    {
        await using IServiceBusApi api = CreateWithTelemetry(TestApplication.SenderApi);

        TracerProvider tracerProvider = api.Services.GetRequiredService<TracerProvider>();
        Assert.DoesNotContain(
            tracerProvider.GetResource().Attributes,
            attribute => attribute.Key == ServiceInstanceIdAttribute
        );
    }

    [Theory]
    [MemberData(nameof(Applications))]
    public async Task Telemetry_ShouldExportToAzureMonitorWithManagedIdentityAndDefaultTraceSampling(
        string application
    )
    {
        await using IServiceBusApi api = CreateWithTelemetry(application);

        AzureMonitorOptions options = GetAzureMonitorOptions(api);
        Assert.Equal(ConnectionString, options.ConnectionString);
        Assert.IsType<ManagedIdentityCredential>(options.Credential);
        Assert.Equal(0.1f, options.SamplingRatio);
        Assert.Null(options.TracesPerSecond);
        Assert.False(options.EnableTraceBasedLogsSampler);
    }

    [Fact]
    public async Task Telemetry_ShouldUseConfiguredTraceSamplingRatio()
    {
        await using IServiceBusApi api = CreateWithTelemetry(
            TestApplication.SenderApi,
            new Dictionary<string, string?> { [TraceSamplingRatioKey] = "0.25" }
        );

        AzureMonitorOptions options = GetAzureMonitorOptions(api);
        Assert.Equal(0.25f, options.SamplingRatio);
    }

    [Fact]
    public async Task Telemetry_ShouldFailStartup_WhenTraceSamplingRatioIsOutOfRange()
    {
        await using IServiceBusApi api = CreateWithTelemetry(
            TestApplication.SenderApi,
            new Dictionary<string, string?> { [TraceSamplingRatioKey] = "1.5" }
        );

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => api.Services);
        Assert.Contains("TraceSamplingRatio", exception.Message);
    }

    [Fact]
    public async Task Telemetry_ShouldEnableAzureSdkActivitySources_WhenConnectionStringIsConfigured()
    {
        await using IServiceBusApi api = CreateWithTelemetry(TestApplication.QueueConsumerApi);

        _ = api.Services;

        Assert.True(AppContext.TryGetSwitch(AzureSdkActivitySourceSwitchName, out bool isEnabled));
        Assert.True(isEnabled);
    }

    [Fact]
    public async Task Telemetry_ShouldSendWarningAndAboveLogsByDefault()
    {
        await using IServiceBusApi api = CreateWithTelemetry(TestApplication.SenderApi);

        LoggerFilterRule rule = Assert.Single(GetOpenTelemetryRules(api), r => r.CategoryName is null);
        Assert.Equal(LogLevel.Warning, rule.LogLevel);
    }

    [Fact]
    public async Task Telemetry_ShouldApplyConfiguredLogLevels()
    {
        await using IServiceBusApi api = CreateWithTelemetry(
            TestApplication.SenderApi,
            new Dictionary<string, string?>
            {
                ["Logging:OpenTelemetry:LogLevel:Default"] = "Error",
                [$"Logging:OpenTelemetry:LogLevel:{LibraryLogCategory}"] = "Information"
            }
        );

        IReadOnlyList<LoggerFilterRule> rules = GetOpenTelemetryRules(api);
        LoggerFilterRule defaultRule = Assert.Single(rules, r => r.CategoryName is null);
        LoggerFilterRule libraryRule = Assert.Single(rules, r => r.CategoryName == LibraryLogCategory);
        Assert.Equal(LogLevel.Error, defaultRule.LogLevel);
        Assert.Equal(LogLevel.Information, libraryRule.LogLevel);
    }

    private IServiceBusApi CreateWithTelemetry(string application)
    {
        return CreateWithTelemetry(application, new Dictionary<string, string?>());
    }

    private IServiceBusApi CreateWithTelemetry(
        string application,
        IReadOnlyDictionary<string, string?> settingOverrides
    )
    {
        Dictionary<string, string?> settings = new(settingOverrides) { [ConnectionStringKey] = ConnectionString };

        return TestApplication.Create(application, _emulator, settings);
    }

    private static AzureMonitorOptions GetAzureMonitorOptions(IServiceBusApi api)
    {
        return api.Services.GetRequiredService<IOptionsMonitor<AzureMonitorOptions>>().CurrentValue;
    }

    private static List<LoggerFilterRule> GetOpenTelemetryRules(IServiceBusApi api)
    {
        LoggerFilterOptions options = api.Services.GetRequiredService<IOptions<LoggerFilterOptions>>().Value;

        return options.Rules
            .Where(rule => rule.ProviderName is "OpenTelemetry" || rule.ProviderName == OpenTelemetryLoggerProviderName)
            .ToList();
    }

    private static string? GetServiceName(BaseProvider provider)
    {
        return provider.GetResource()
            .Attributes.Where(attribute => attribute.Key == ServiceNameAttribute)
            .Select(attribute => attribute.Value as string)
            .SingleOrDefault();
    }
}
