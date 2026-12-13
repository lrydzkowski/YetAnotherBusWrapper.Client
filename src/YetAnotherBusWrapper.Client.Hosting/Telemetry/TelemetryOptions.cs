using System.ComponentModel.DataAnnotations;

namespace YetAnotherBusWrapper.Client.Hosting.Telemetry;

public sealed class TelemetryOptions
{
    public const string SectionName = "Telemetry";
    public const string ConnectionStringKey = "APPLICATIONINSIGHTS_CONNECTION_STRING";
    public const float DefaultTraceSamplingRatio = 0.1f;

    [Range(0.0, 1.0)]
    public float TraceSamplingRatio { get; set; } = DefaultTraceSamplingRatio;
}
