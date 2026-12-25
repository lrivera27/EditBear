using System.Diagnostics;
using EditBear.Writing;

namespace EditBear.Setup;

public class SetupCommand(
    SetupUseCase setupUseCase,
    ChangeReport report,
    TextWriter output,
    TextWriter error)
{
    public int Run(List<string> arguments, bool summary)
    {
        var timer = Stopwatch.StartNew();
        if (arguments is not (["setup", _] or ["setup", _, _])
            || arguments[^1] is not ("--preview" or "--apply"))
        {
            error.WriteLine("Use setup [folder] --preview or setup [folder] --apply.");
            return 1;
        }

        var directory = arguments.Count == 3 ? arguments[1] : ".";
        var preview = arguments[^1] == "--preview";
        var result = Configure(directory, preview);
        if (result.Error != null)
        {
            error.WriteLine(result.Error);
            return 1;
        }

        if (result.Configured)
        {
            output.WriteLine($"EditBear already configured at {result.Path}");
            return 0;
        }

        if (preview)
        {
            output.WriteLine($"Would create {result.Path}");
            return 0;
        }

        output.WriteLine($"Verified 1 written file at {result.Path}");
        if (summary)
        {
            var line = report.Summary("installed the project skill", 1, timer.Elapsed);
            output.WriteLine(line);
        }

        return 0;
    }

    private SetupResult Configure(string directory, bool preview)
    {
        try
        {
            return setupUseCase.Execute(directory, preview);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return new SetupResult { Error = failure.Message };
        }
    }
}
