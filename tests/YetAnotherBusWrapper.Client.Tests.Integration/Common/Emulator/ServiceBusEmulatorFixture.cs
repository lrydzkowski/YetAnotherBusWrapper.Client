using Testcontainers.ServiceBus;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;

public sealed class ServiceBusEmulatorFixture : IAsyncLifetime
{
    public const string QueueName = "sbq-load-test";

    public const string TopicName = "sbt-load-test";

    public const string SubscriptionName = "sbs-load-test";

    private const string EmulatorImage = "mcr.microsoft.com/azure-messaging/servicebus-emulator:2.0.1";

    private static readonly string ConfigPath = Path.Combine(
        AppContext.BaseDirectory,
        "Common",
        "Emulator",
        "EmulatorConfig.json"
    );

    private readonly ServiceBusContainer _container = new ServiceBusBuilder(EmulatorImage)
        .WithAcceptLicenseAgreement(true)
        .WithConfig(ConfigPath)
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public string AdministrationConnectionString => _container.GetHttpConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _container.DisposeAsync();
    }
}
