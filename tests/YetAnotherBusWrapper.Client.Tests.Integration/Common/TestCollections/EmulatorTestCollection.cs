using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;

[CollectionDefinition(CollectionName)]
public class EmulatorTestCollection : ICollectionFixture<ServiceBusEmulatorFixture>
{
    public const string CollectionName = "Integration.Emulator";
}
