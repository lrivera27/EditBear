using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace EditBear;

internal static class CommandFailure
{
    public static int Unexpected(
        Exception exception,
        TextWriter error,
        string message = "Unexpected EditBear failure. Check the affected files before retrying.",
        [CallerMemberName] string caller = "")
    {
        // Avoid logging source text, arguments or local filesystem paths
        Trace.TraceError("Unexpected EditBear failure in {0}: {1}", caller, exception.GetType().Name);
        error.WriteLine(message);

        return 1;
    }
}
