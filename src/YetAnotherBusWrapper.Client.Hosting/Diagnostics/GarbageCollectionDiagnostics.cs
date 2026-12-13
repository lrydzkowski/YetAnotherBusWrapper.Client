using System.Runtime;

namespace YetAnotherBusWrapper.Client.Hosting.Diagnostics;

public sealed class GarbageCollectionDiagnostics
{
    private const int Gen2Index = 2;
    private const int LargeObjectHeapIndex = 3;

    public GarbageCollectionReport CollectAndReport()
    {
        HeapStatistics before = CaptureHeapStatistics();
        ForceFullCompactingCollection();
        HeapStatistics after = CaptureHeapStatistics();

        return new GarbageCollectionReport(before, after);
    }

    private static void ForceFullCompactingCollection()
    {
        CollectFullHeap();
        GC.WaitForPendingFinalizers();
        CollectFullHeap();
    }

    private static void CollectFullHeap()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    private static HeapStatistics CaptureHeapStatistics()
    {
        GCMemoryInfo memoryInfo = GC.GetGCMemoryInfo();
        ReadOnlySpan<GCGenerationInfo> generations = memoryInfo.GenerationInfo;

        return new HeapStatistics(
            GC.GetTotalMemory(forceFullCollection: false),
            generations[Gen2Index].SizeAfterBytes,
            generations[LargeObjectHeapIndex].SizeAfterBytes,
            Environment.WorkingSet,
            GC.CollectionCount(0),
            GC.CollectionCount(1),
            GC.CollectionCount(2)
        );
    }
}
