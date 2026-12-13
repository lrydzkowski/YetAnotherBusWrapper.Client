namespace YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;

public interface IServiceBusApi : IAsyncDisposable
{
    IServiceProvider Services { get; }

    HttpClient CreateClient();
}
