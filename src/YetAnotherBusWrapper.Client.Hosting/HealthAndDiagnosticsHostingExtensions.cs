using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using YetAnotherBusWrapper.Client.Hosting.Diagnostics;
using YetAnotherBusWrapper.Client.Hosting.Health;

namespace YetAnotherBusWrapper.Client.Hosting;

public static class HealthAndDiagnosticsHostingExtensions
{
    public static IHostApplicationBuilder AddHealthAndDiagnostics(this IHostApplicationBuilder builder)
    {
        builder.AddHealthEndpoints();
        builder.AddGarbageCollectionDiagnostics();

        return builder;
    }

    public static IEndpointRouteBuilder MapHealthAndDiagnosticsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthEndpoints();
        endpoints.MapGarbageCollectionDiagnosticsEndpoint();

        return endpoints;
    }
}
