namespace YetAnotherBusWrapper.Client.Hosting.Diagnostics;

public sealed record GarbageCollectionReport(HeapStatistics Before, HeapStatistics After);
