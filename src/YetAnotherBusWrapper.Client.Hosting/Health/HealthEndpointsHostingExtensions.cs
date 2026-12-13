using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace YetAnotherBusWrapper.Client.Hosting.Health;

public static class HealthEndpointsHostingExtensions
{
    public const string LivenessPath = "/health/live";
    public const string ReadinessPath = "/health/ready";

    public static IHostApplicationBuilder AddHealthEndpoints(this IHostApplicationBuilder builder)
    {
        builder.Services.AddHealthChecks().AddYetAnotherBusWrapper();

        return builder;
    }

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks(
            LivenessPath,
            new HealthCheckOptions
            {
                Predicate = _ => false,
                ResponseWriter = HealthReportResponseWriter.WriteAsync
            }
        );
        endpoints.MapHealthChecks(
            ReadinessPath,
            new HealthCheckOptions { ResponseWriter = HealthReportResponseWriter.WriteAsync }
        );

        return endpoints;
    }
}
