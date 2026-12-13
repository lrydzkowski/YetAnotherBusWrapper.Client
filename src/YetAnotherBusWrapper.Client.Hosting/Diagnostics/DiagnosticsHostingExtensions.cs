using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using YetAnotherBusWrapper.Client.Hosting.Security;

namespace YetAnotherBusWrapper.Client.Hosting.Diagnostics;

public static class DiagnosticsHostingExtensions
{
    public const string GarbageCollectionPath = "/diagnostics/gc";

    public static IHostApplicationBuilder AddGarbageCollectionDiagnostics(this IHostApplicationBuilder builder)
    {
        builder.Services.TryAddSingleton<GarbageCollectionDiagnostics>();

        return builder;
    }

    public static IEndpointRouteBuilder MapGarbageCollectionDiagnosticsEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
                GarbageCollectionPath,
                (GarbageCollectionDiagnostics diagnostics) => TypedResults.Ok(diagnostics.CollectAndReport())
            )
            .WithSummary("Forces a full blocking compacting garbage collection and reports heap statistics.")
            .RequireApiKey();

        return endpoints;
    }
}
