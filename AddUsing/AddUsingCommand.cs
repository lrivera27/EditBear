using EditBear.FileEdits;
using EditBear.Reporting;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.AddUsing;

internal class AddUsingCommand(AddUsingUseCase addUsing)
{
    public int Run(List<string> arguments, WriteSummary? summary, List<string> references)
    {
        if (arguments is not [_, var file, var name, "--apply" or "--preview"]
            || !file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || !SyntaxFacts.IsValidIdentifier(name))
        {
            Console.Error.WriteLine("Usage: add-using File.cs TypeName --preview|--apply");
            return 1;
        }

        var preview = arguments[^1] == "--preview";
        var result = addUsing.Execute(file, name, references, preview);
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
