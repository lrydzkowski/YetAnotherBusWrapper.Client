namespace YetAnotherBusWrapper.Client.Hosting.Security;

public sealed class ApiKeyOptions
{
    public const string ConfigurationKey = "ApiKey";

    public string? ApiKey { get; set; }
}
