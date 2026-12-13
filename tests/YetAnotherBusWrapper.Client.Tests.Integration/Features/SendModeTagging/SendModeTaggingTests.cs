using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.Emulator;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.TestCollections;
using YetAnotherBusWrapper.Client.Tests.Integration.Common.WebApplication;
using SenderApiProgram = YetAnotherBusWrapper.Client.SenderApi.Program;

namespace YetAnotherBusWrapper.Client.Tests.Integration.Features.SendModeTagging;

[Collection(EmulatorTestCollection.CollectionName)]
public class SendModeTaggingTests
{
    private const string HostingMeterName = "Microsoft.AspNetCore.Hosting";
    private const string RequestDurationInstrumentName = "http.server.request.duration";
    private const string SendModeTagName = "yabw.send_mode";
    private const string RouteTagName = "http.route";
    private const string AspNetCoreActivitySourceName = "Microsoft.AspNetCore";
    private const string TraceParentHeaderName = "traceparent";

    private readonly ServiceBusEmulatorFixture _emulator;

    public SendModeTaggingTests(ServiceBusEmulatorFixture emulator)
    {
        _emulator = emulator;
    }

    [Theory]
    [InlineData("/messages/queue", "single")]
    [InlineData("/messages/queue", "batch")]
    [InlineData("/messages/topic", "single")]
    [InlineData("/messages/topic", "batch")]
    public async Task SendMessages_ShouldTagRequestDurationMetricWithSendMode(string path, string mode)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using MetricCollector<double> requestDuration = new(
            senderApi.Services.GetRequiredService<IMeterFactory>(),
            HostingMeterName,
            RequestDurationInstrumentName
        );
        using HttpClient senderClient = senderApi.CreateClient();

        using HttpResponseMessage response = await senderClient.PostAsJsonAsync(
            path,
            new { count = 2, mode },
            cancellationToken
        );
        await requestDuration.WaitForMeasurementsAsync(1, TimeSpan.FromSeconds(10));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        CollectedMeasurement<double> measurement = Assert.Single(requestDuration.GetMeasurementSnapshot());
        Assert.Equal(path, measurement.Tags[RouteTagName]);
        Assert.Equal(mode, measurement.Tags[SendModeTagName]);
    }

    [Theory]
    [InlineData("/messages/queue", "single")]
    [InlineData("/messages/topic", "batch")]
    public async Task SendMessages_ShouldTagRequestActivityWithSendMode(string path, string mode)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        ActivityTraceId traceId = ActivityTraceId.CreateRandom();
        TaskCompletionSource<Activity> requestActivity = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ActivityListener listener = CreateRequestActivityListener(traceId, requestActivity);
        await using ServiceBusApiFactory<SenderApiProgram> senderApi = new(_emulator);
        using HttpClient senderClient = senderApi.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { count = 2, mode })
        };
        request.Headers.Add(TraceParentHeaderName, $"00-{traceId.ToHexString()}-{ActivitySpanId.CreateRandom().ToHexString()}-01");

        using HttpResponseMessage response = await senderClient.SendAsync(request, cancellationToken);
        Activity activity = await requestActivity.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(mode, activity.GetTagItem(SendModeTagName));
    }

    private static ActivityListener CreateRequestActivityListener(
        ActivityTraceId traceId,
        TaskCompletionSource<Activity> requestActivity
    )
    {
        ActivityListener listener = new()
        {
            ShouldListenTo = source => source.Name == AspNetCoreActivitySourceName,
            Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.TraceId == traceId)
                {
                    requestActivity.TrySetResult(activity);
                }
            }
        };
        ActivitySource.AddActivityListener(listener);

        return listener;
    }
}
