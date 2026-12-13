using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace YetAnotherBusWrapper.Client.Hosting.Health;

internal static class HealthReportResponseWriter
{
    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        return context.Response.WriteAsJsonAsync(ToResponse(report), context.RequestAborted);
    }

    private static HealthReportResponse ToResponse(HealthReport report)
    {
        List<HealthCheckEntryResponse> checks = report.Entries
            .Select(
                entry => new HealthCheckEntryResponse(
                    entry.Key,
                    entry.Value.Status.ToString(),
                    entry.Value.Description,
                    entry.Value.Duration.TotalMilliseconds
                )
            )
            .ToList();

        return new HealthReportResponse(report.Status.ToString(), checks);
    }
}
