namespace YetAnotherBusWrapper.Client.Hosting.Health;

public sealed record HealthCheckEntryResponse(
    string Name,
    string Status,
    string? Description,
    double DurationMilliseconds
);
