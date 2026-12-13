namespace YetAnotherBusWrapper.Client.Hosting.Health;

public sealed record HealthReportResponse(string Status, IReadOnlyList<HealthCheckEntryResponse> Checks);
