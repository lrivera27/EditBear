using EditBear.BuildDiagnostics;
using EditBear.FileEdits;
using EditBear.Reporting;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.AddUsing;

internal class AddUsingCommand(AddUsingUseCase addUsing)
{
    public int Run(List<string> arguments, WriteSummary? summary, List<string> references)
    {
        var preview = arguments[^1] == "--preview";
        AddUsingResult result;
        if (arguments is [_, "--from-build", "--apply" or "--preview"] && references.Count == 0 && Console.IsInputRedirected)
        {
            var error = SummarizeBuildUseCase.SingleError(Console.In);
            if (error == null)
            {
                Console.Error.WriteLine("Pipe one distinct CS0246 error from the current C# project.");
                return 1;
            }

            result = addUsing.Execute(error, preview);
        }
        else if (arguments is [_, var file, var name, "--apply" or "--preview"]
            && file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && SyntaxFacts.IsValidIdentifier(name))
        {
            result = addUsing.Execute(file, name, references, preview);
        }
        else
        {
            Console.Error.WriteLine("Usage: add-using File.cs TypeName --preview|--apply or pipe a build to add-using --from-build --preview|--apply");
            return 1;
        }

        if (result.Files.Succeeded && summary == null)
        {
            Console.WriteLine($"using {result.Namespace};");
        }

        var report = summary?.Format(result.Files, $"added using {result.Namespace}");
        return FileEditReport.Print(result.Files, Environment.CurrentDirectory, preview, report);
    }

    public static AddUsingCommand Create()
    {
        var apply = ApplyFileEditsUseCase.Create();
        var addUsing = new AddUsingUseCase(apply);
        return new AddUsingCommand(addUsing);
    }
}
