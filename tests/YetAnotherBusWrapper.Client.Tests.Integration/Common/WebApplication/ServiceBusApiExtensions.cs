using YetAnotherBusWrapper.Client.Hosting.Security;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;

public static class ServiceBusApiExtensions
{
    public static HttpClient CreateClientWithApiKey(this IServiceBusApi api, string? apiKey)
    {
        HttpClient client = api.CreateClient();
        client.DefaultRequestHeaders.Remove(ApiKeyEndpointFilter.HeaderName);
        if (apiKey is not null)
        {
            client.DefaultRequestHeaders.Add(ApiKeyEndpointFilter.HeaderName, apiKey);
        }

        return client;
    }
}
