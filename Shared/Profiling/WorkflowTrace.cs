using System.Diagnostics;

namespace EditBear.Profiling;

internal sealed class WorkflowTrace : IDisposable
{
    // Workflow calls are synchronous. Parallel work inside a use case belongs to that call
    [field: ThreadStatic]
    internal static WorkflowTrace? Current { get; private set; }

    private readonly WorkflowLog log;
    private readonly WorkflowTrace? parent;
    private readonly int id;
    private readonly string operation;
    private readonly string route;
    private readonly long started;
    private readonly long initialBytes;
    private long elapsed;
    private long allocated;
    private long childTime;
    private long childBytes;
    private string status = "exception";

    private WorkflowTrace(WorkflowLog log, string operation, string route, bool skipped)
    {
        this.log = log;
        this.operation = operation;
        this.route = route;
        parent = Current;
        Current = this;
        id = log.Add(this);

        if (skipped)
        {
            status = "skipped";

            return;
        }

        initialBytes = GC.GetTotalAllocatedBytes(precise: true);
        started = Stopwatch.GetTimestamp();
    }

    public static WorkflowTrace? Start(object target, string route, bool skipped)
    {
        var log = route == "command" ? WorkflowLog.Open() : Current?.log;

        if (log == null)
            return null;

        var operation = target.GetType().Name;

        return new WorkflowTrace(log, operation, route, skipped);
    }

    public void Complete(int exitCode)
    {
        status = exitCode == 0 ? "success" : "failure";
    }

    public void Complete<T>(Result<T> result) where T : notnull
    {
        if (status == "skipped")
            return;

        status = result is Result<T>.Success ? "success" : "failure";
    }

    public void Dispose()
    {
        Current = parent;

        if (status == "skipped")
            return;

        elapsed = Stopwatch.GetTimestamp() - started;
        allocated = GC.GetTotalAllocatedBytes(precise: true) - initialBytes;

        if (parent == null)
        {
            log.Write();

            return;
        }

        parent.childTime += elapsed;
        parent.childBytes += allocated;
    }

    public string Row()
    {
        var total = Stopwatch.GetElapsedTime(0, elapsed);
        var own = Stopwatch.GetElapsedTime(0, elapsed - childTime);
        var ownBytes = allocated - childBytes;

        return FormattableString.Invariant(
            $"{id},{parent?.id},{operation},{route},{status},{total.TotalMilliseconds:F4},{own.TotalMilliseconds:F4},{allocated},{ownBytes}");
    }
}
