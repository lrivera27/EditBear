using System.Diagnostics;

namespace EditBear;

internal static class CommandFailure
{
    public static int Unexpected(Exception exception, TextWriter error)
    {
        // Avoid logging source text, arguments or local filesystem paths
        Trace.TraceError("Unexpected EditBear failure in {0}: {1}", exception.TargetSite?.Name, exception.GetType().Name);
        error.WriteLine("Unexpected EditBear failure. Check the affected files before retrying.");

        return 1;
    }
}
