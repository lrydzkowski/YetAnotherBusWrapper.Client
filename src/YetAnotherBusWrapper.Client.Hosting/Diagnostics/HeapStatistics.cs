namespace YetAnotherBusWrapper.Client.Hosting.Diagnostics;

public sealed record HeapStatistics(
    long TotalHeapBytes,
    long Gen2SizeBytes,
    long LargeObjectHeapSizeBytes,
    long WorkingSetBytes,
    int Gen0Collections,
    int Gen1Collections,
    int Gen2Collections
);
