using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace YetAnotherBusWrapper.Client.SenderApi.Common.Sending;

public static class SendModeTelemetry
{
    public const string TagName = "yabw.send_mode";

    public static void TagRequest(HttpContext httpContext, string mode)
    {
        httpContext.Features.Get<IHttpMetricsTagsFeature>()?.Tags.Add(new KeyValuePair<string, object?>(TagName, mode));
        httpContext.Features.Get<IHttpActivityFeature>()?.Activity.SetTag(TagName, mode);
    }
}
