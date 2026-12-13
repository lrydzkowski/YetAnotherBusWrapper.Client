using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using YetAnotherBusWrapper.Client.Hosting.Security;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;

public sealed class ServiceBusApiFactory<TEntryPoint> : WebApplicationFactory<TEntryPoint>, IServiceBusApi
    where TEntryPoint : class
{
    public const string ApiKey = "integration-test-api-key";

    private readonly ServiceBusEmulatorFixture _emulator;
    private readonly IReadOnlyDictionary<string, string?> _settingOverrides;

    public ServiceBusApiFactory(ServiceBusEmulatorFixture emulator)
        : this(emulator, new Dictionary<string, string?>())
    {
    }

    public ServiceBusApiFactory(
        ServiceBusEmulatorFixture emulator,
        IReadOnlyDictionary<string, string?> settingOverrides
    )
    {
        _emulator = emulator;
        _settingOverrides = settingOverrides;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach ((string key, string? value) in _settingOverrides)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureAppConfiguration(
            (_, configBuilder) => configBuilder
                .AddInMemoryCollection(BuildEmulatorSettings())
                .AddInMemoryCollection(_settingOverrides)
        );
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Add(ApiKeyEndpointFilter.HeaderName, ApiKey);
    }

    private Dictionary<string, string?> BuildEmulatorSettings()
    {
        return new Dictionary<string, string?>
        {
            [ApiKeyOptions.ConfigurationKey] = ApiKey,
            ["ServiceBus:ConnectionString"] = _emulator.ConnectionString,
            ["ServiceBus:AdministrationConnectionString"] = _emulator.AdministrationConnectionString,
            ["ServiceBus:Queue:QueueName"] = ServiceBusEmulatorFixture.QueueName,
            ["ServiceBus:Queue:CreateOnStartup"] = "false",
            ["ServiceBus:Topic:TopicName"] = ServiceBusEmulatorFixture.TopicName,
            ["ServiceBus:Topic:CreateOnStartup"] = "false",
            ["ServiceBus:Subscription:SubscriptionName"] = ServiceBusEmulatorFixture.SubscriptionName,
            ["ServiceBus:Subscription:CreateOnStartup"] = "false"
        };
    }
}
