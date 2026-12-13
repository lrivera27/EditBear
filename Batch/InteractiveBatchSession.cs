using EditBear.ExtractTypes;
using EditBear.FileEdits;
using EditBear.InspectSource;
using EditBear.Reporting;

namespace EditBear.Batch;

internal class InteractiveBatchSession(
    BatchOrchestrator workflow,
    BatchYamlParser parser,
    InspectSourceUseCase inspectSource)
{
    private readonly string _directory = Directory.GetCurrentDirectory();
    private string? _lastLine;

    public int Run(bool includeSummary)
    {
        while (true)
        {
            var batch = parser.Parse(ReadYamlLine, PreviewStep, CompleteEdit);
            if (_lastLine is null)
            {
                return 0;
            }

            if (_lastLine == ":reset")
            {
                Console.WriteLine("Reset");
                continue;
            }

            if (batch.Error.Length > 0 || _lastLine != ":apply")
            {
                Console.Error.WriteLine(batch.Error);
                return 1;
            }

            var status = Apply(batch.Steps, includeSummary);
            if (status != 0)
            {
                return status;
            }
        }
    }

    private int Apply(List<IFileEditRequest> steps, bool includeSummary)
    {
        // Revalidate the whole batch against current files before writing
        var summary = includeSummary ? new WriteSummary() : null;
        var status = BatchCommand.RunAndReport(workflow, steps, _directory, preview: false, summary);
        if (status == 0 && !includeSummary)
        {
            Console.WriteLine("Applied");
        }

        return status;
    }

    private string? ReadYamlLine()
    {
        _lastLine = Console.ReadLine();
        if (_lastLine is ":apply" or ":reset")
        {
            return null;
        }

        return _lastLine;
    }

    private void CompleteEdit(string path, string scope)
    {
        if (path.Length == 0)
        {
            Console.WriteLine("      from: File.cs");
            return;
        }

        var result = inspectSource.Execute(path, scope.Length == 0 ? null : scope);
        if (result.Error.Length > 0)
        {
            Console.WriteLine(result.Error);
            return;
        }

        Console.WriteLine(result.RemainingSource);
        Console.WriteLine(scope.Length == 0 ? "      in: MethodName" : "      find: 'literal'");
    }

    private void PreviewStep(IFileEditRequest step)
    {
        var result = workflow.Orchestrate([step], preview: true, batchDirectory: _directory);
        if (!result.Succeeded)
        {
            Console.WriteLine($"Preview failed: {result.Error}");
            return;
        }

        if (step is ExtractTypesRequest { ExtractAll: true })
        {
            var names = result.ChangedFilePaths.Skip(1).Select(Path.GetFileNameWithoutExtension);
            Console.WriteLine($"Types: {string.Join(", ", names)}");
            return;
        }

        Console.WriteLine($"Step ready: {result.ChangedFilePaths.Count} file(s)");
    }
}
