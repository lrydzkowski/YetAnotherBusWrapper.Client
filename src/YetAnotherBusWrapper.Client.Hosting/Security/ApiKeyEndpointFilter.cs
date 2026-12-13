using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace YetAnotherBusWrapper.Client.Hosting.Security;

public sealed class ApiKeyEndpointFilter : IEndpointFilter
{
    public const string HeaderName = "X-Api-Key";

    private readonly byte[] _expectedKeyHash;

    public ApiKeyEndpointFilter(IOptions<ApiKeyOptions> options)
    {
        _expectedKeyHash = HashKey(options.Value.ApiKey ?? string.Empty);
    }

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (!HasValidApiKey(context.HttpContext.Request))
        {
            return ValueTask.FromResult<object?>(TypedResults.Unauthorized());
        }

        return next(context);
    }

    private bool HasValidApiKey(HttpRequest request)
    {
        if (!request.Headers.TryGetValue(HeaderName, out var values) || values.Count != 1)
        {
            return false;
        }

        byte[] providedKeyHash = HashKey(values[0] ?? string.Empty);

        return CryptographicOperations.FixedTimeEquals(providedKeyHash, _expectedKeyHash);
    }

    private static byte[] HashKey(string key)
    {
        return SHA256.HashData(Encoding.UTF8.GetBytes(key));
    }
}
