using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using YetAnotherBusWrapper.Client.Hosting.Metrics;

namespace YetAnotherBusWrapper.Client.Hosting.Telemetry;

public static class TelemetryHostingExtensions
{
    private const string ServiceBusActivitySourceName = "Azure.Messaging.ServiceBus.*";
    private const string AzureSdkActivitySourceSwitchName = "Azure.Experimental.EnableActivitySource";
    private const string OpenTelemetryLoggerProviderAlias = "OpenTelemetry";
    private const LogLevel DefaultOpenTelemetryLogLevel = LogLevel.Warning;

    private static readonly string[] MeterNames =
    [
        "System.Runtime",
        "Microsoft.AspNetCore.Hosting",
        "Microsoft.AspNetCore.Routing",
        "Microsoft.AspNetCore.Diagnostics",
        "Microsoft.AspNetCore.Server.Kestrel",
        ConsumerMetrics.MeterName
    ];

    private static readonly string OpenTelemetryLoggerProviderName = typeof(OpenTelemetryLoggerProvider).FullName!;

    public static IHostApplicationBuilder AddTelemetry(this IHostApplicationBuilder builder, string cloudRoleName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cloudRoleName);
        string? connectionString = builder.Configuration[TelemetryOptions.ConnectionStringKey];
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return builder;
        }

        EnableAzureSdkActivitySources();
        builder.AddTelemetryOptions();
        builder.AddAzureMonitorExport(connectionString, cloudRoleName);
        builder.Services.Configure<LoggerFilterOptions>(AddDefaultOpenTelemetryLogLevel);

        return builder;
    }

    private static void EnableAzureSdkActivitySources()
    {
        AppContext.SetSwitch(AzureSdkActivitySourceSwitchName, true);
    }

    private static void AddTelemetryOptions(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<TelemetryOptions>()
            .Bind(builder.Configuration.GetSection(TelemetryOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddOptions<AzureMonitorOptions>()
            .Configure<IOptions<TelemetryOptions>>(
                (azureMonitor, telemetry) => azureMonitor.SamplingRatio = telemetry.Value.TraceSamplingRatio
            );
    }

    private static void AddAzureMonitorExport(
        this IHostApplicationBuilder builder,
        string connectionString,
        string cloudRoleName
    )
    {
        builder.Services.AddOpenTelemetry()
            .UseAzureMonitor(options => ConfigureAzureMonitor(options, connectionString))
            .ConfigureResource(
                resource => resource.AddService(cloudRoleName, autoGenerateServiceInstanceId: false)
            )
            .WithMetrics(metrics => metrics.AddMeter(MeterNames).AddProcessInstrumentation())
            .WithTracing(tracing => tracing.AddSource(ServiceBusActivitySourceName));
    }

    private static void ConfigureAzureMonitor(AzureMonitorOptions options, string connectionString)
    {
        options.ConnectionString = connectionString;
        options.Credential = new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned);
        options.TracesPerSecond = null;
        options.EnableTraceBasedLogsSampler = false;
    }

    private static void AddDefaultOpenTelemetryLogLevel(LoggerFilterOptions options)
    {
        bool hasConfiguredDefault = options.Rules.Any(
            rule => rule.CategoryName is null && IsOpenTelemetryProvider(rule.ProviderName)
        );
        if (hasConfiguredDefault)
        {
            return;
        }

        options.Rules.Add(
            new LoggerFilterRule(
                OpenTelemetryLoggerProviderName,
                categoryName: null,
                DefaultOpenTelemetryLogLevel,
                filter: null
            )
        );
    }

    private static bool IsOpenTelemetryProvider(string? providerName)
    {
        return providerName == OpenTelemetryLoggerProviderAlias
            || providerName == OpenTelemetryLoggerProviderName;
    }
}
