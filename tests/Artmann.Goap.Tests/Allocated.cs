namespace Artmann.Goap.Tests;

internal static class Allocated
{
    // The bytes a thousand runs allocate, after a thousand runs to warm up.
    public static long By(Action run)
    {
        Repeat(run);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Repeat(run);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static void Repeat(Action run)
    {
        for (var i = 0; i < 1000; i++)
        {
            run();
        }
    }
}
