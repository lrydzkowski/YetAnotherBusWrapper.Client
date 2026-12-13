using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace YetAnotherBusWrapper.Client.Hosting.Security;

public static class ApiKeyHostingExtensions
{
    public static IHostApplicationBuilder AddApiKeyProtection(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<ApiKeyOptions>()
            .Configure<IConfiguration>(
                (options, configuration) => options.ApiKey = configuration[ApiKeyOptions.ConfigurationKey]
            )
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ApiKey),
                $"Configuration value '{ApiKeyOptions.ConfigurationKey}' is required to protect endpoints with the '{ApiKeyEndpointFilter.HeaderName}' header."
            )
            .ValidateOnStart();

        return builder;
    }

    public static TBuilder RequireApiKey<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder
            .AddEndpointFilter<TBuilder, ApiKeyEndpointFilter>()
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(void)));
    }
}
