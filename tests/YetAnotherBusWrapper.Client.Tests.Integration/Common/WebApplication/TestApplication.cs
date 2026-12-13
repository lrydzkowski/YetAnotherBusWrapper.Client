using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using QueueConsumerApiProgram = YetAnotherBusWrapper.Client.QueueConsumerApi.Program;
using SenderApiProgram = YetAnotherBusWrapper.Client.SenderApi.Program;
using TopicConsumerApiProgram = YetAnotherBusWrapper.Client.TopicConsumerApi.Program;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;

public static class TestApplication
{
    public const string SenderApi = "SenderApi";
    public const string QueueConsumerApi = "QueueConsumerApi";
    public const string TopicConsumerApi = "TopicConsumerApi";

    public static IReadOnlyList<string> All { get; } = [SenderApi, QueueConsumerApi, TopicConsumerApi];

    public static IServiceBusApi Create(string application, ServiceBusEmulatorFixture emulator)
    {
        return Create(application, emulator, new Dictionary<string, string?>());
    }

    public static IServiceBusApi Create(
        string application,
        ServiceBusEmulatorFixture emulator,
        IReadOnlyDictionary<string, string?> settingOverrides
    )
    {
        return application switch
        {
            SenderApi => new ServiceBusApiFactory<SenderApiProgram>(emulator, settingOverrides),
            QueueConsumerApi => new ServiceBusApiFactory<QueueConsumerApiProgram>(emulator, settingOverrides),
            TopicConsumerApi => new ServiceBusApiFactory<TopicConsumerApiProgram>(emulator, settingOverrides),
            _ => throw new ArgumentOutOfRangeException(nameof(application), application, "Unknown test application.")
        };
    }
}
