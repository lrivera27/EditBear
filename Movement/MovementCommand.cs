using EditBear.Writing;
using System.Diagnostics;
using System.Xml;

namespace EditBear.Movement;

public class MovementCommand(
    bool summary,
    TextWriter output,
    TextWriter error,
    ChangeReport report,
    MovementFiles files,
    MoveMethodUseCase methods,
    MoveTypeUseCase types,
    ManageFilesUseCase manage)
{
    public int Run(List<string> arguments)
    {
        var timer = Stopwatch.StartNew();
        if (arguments.Count < 3 || arguments[^1] is not ("--apply" or "--preview"))
        {
            return Fail("End with --preview or --apply.");
        }

        var preview = arguments[^1] == "--preview";
        var request = arguments[..^1];
        var plan = new MovementPlan();
        try
        {
            var failure = request[0] switch
            {
                "move-method" or "move-tests" => methods.Execute(request, plan),
                "move-type" => types.Execute(request, plan),
                "move-file" or "delete-files" => manage.Execute(request, plan),
                _ => "Unknown movement command."
            };
            if (failure != null)
            {
                return Fail(failure);
            }

            var problem = files.Commit(plan, preview);
            if (problem != null)
            {
                return Fail(problem);
            }

            Report(plan, preview, timer.Elapsed);
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException
            or XmlException or BadImageFormatException or InvalidOperationException)
        {
            return Fail(exception.Message);
        }
    }

    private int Fail(string message)
    {
        error.WriteLine(message);
        return 1;
    }

    private void Report(MovementPlan plan, bool preview, TimeSpan elapsed)
    {
        var paths = plan.Changes.Select(change => change.Path).Concat(plan.Removals.Keys)
            .Select(path => Path.GetRelativePath(Environment.CurrentDirectory, path)).ToList();
        if (plan.CopyDestination != null)
        {
            paths.Insert(0, plan.CopyDestination);
        }

        var deletion = plan.Changes.Count == 0 && plan.CopyDestination == null;
        var label = preview ? "Would delete" : "Deleted";
        var lines = deletion ? paths.Select(path => label + " " + path) : report.Paths(paths, preview, false);
        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        if (preview)
        {
            return;
        }

        var unit = paths.Count == 1 ? "file" : "files";
        var written = plan.Removals.Count == 0 ? "written " : "";
        var verification = deletion ? $"Verified removal of {paths.Count} {unit}." : $"Verified {paths.Count} {written}{unit}.";
        var result = summary ? report.Summary(plan.Action, paths.Count, elapsed) : verification;
        output.WriteLine(result);
    }
}



