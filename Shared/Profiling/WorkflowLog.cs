using System.Diagnostics;

namespace EditBear.Profiling;

internal class WorkflowLog
{
    private const string DirectoryVariable = "EDITBEAR_PROFILE";
    private const string Header = "id,parent_id,operation,route,status,elapsed_ms,self_ms,allocated_bytes,self_bytes";
    private readonly List<WorkflowTrace> entries = [];
    private readonly string? directory;

    private WorkflowLog(string? directory)
    {
        this.directory = directory;
    }

    public static WorkflowLog? Open()
    {
        var directory = Environment.GetEnvironmentVariable(DirectoryVariable);

        if (directory != null && Path.IsPathFullyQualified(directory) && Directory.Exists(directory))
            return new WorkflowLog(directory);

        return Debugger.IsAttached ? new WorkflowLog(null) : null;
    }

    public int Add(WorkflowTrace entry)
    {
        entries.Add(entry);

        return entries.Count;
    }

    public void Write()
    {
        // Defer formatting and I/O until the entire command has finished
        var lines = entries
            .Select(entry => entry.Row())
            .Prepend(Header)
            .ToList();

        if (Debugger.IsAttached)
        {
            foreach (var line in lines)
            {
                Debug.WriteLine(line);
            }
        }

        if (directory == null)
            return;

        try
        {
            var path = Path.Combine(directory, $"editbear-{Guid.NewGuid():N}.csv");
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(stream);

            foreach (var line in lines)
            {
                writer.WriteLine(line);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An unavailable profile directory must never change the command's result
            Debug.WriteLine("EditBear could not save the workflow profile.");
        }
    }
}
