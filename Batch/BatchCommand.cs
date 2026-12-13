using System.Text;
using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;
using EditBear.InspectSource;
using EditBear.Reporting;

namespace EditBear.Batch;

internal class BatchCommand(
    BatchOrchestrator workflow,
    BatchYamlParser parser,
    InspectSourceUseCase inspectSource)
{
    public int Run(IReadOnlyList<string> arguments, WriteSummary? summary)
    {
        var interactive = arguments.Count == 2 && arguments[1] == "--interactive";
        if (!interactive && (arguments.Count != 3 || arguments[2] is not ("--preview" or "--apply")))
        {
            Console.Error.WriteLine("Usage: batch edits.yaml --preview|--apply or batch --interactive");
            return 1;
        }

        try
        {
            if (interactive)
            {
                var session = new InteractiveBatchSession(workflow, parser, inspectSource);
                return session.Run(summary != null);
            }

            return RunFile(arguments[1], arguments[2] == "--preview", summary);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Could not read the batch or resolve its paths. {exception.Message}");
            return 1;
        }
    }

    public static BatchCommand Create()
    {
        var planSourceEdit = new PlanSourceEditUseCase();
        var planChanges = new PlanSourceChangesUseCase(planSourceEdit);
        var planExtraction = new PlanFileExtractionUseCase(planSourceEdit);
        var enumExtractor = new CSharpEnumExtractor();
        var planEnums = new PlanEnumExtractionUseCase(planExtraction, enumExtractor);
        var typeExtractor = new CSharpTypeExtractor();
        var planTypes = new PlanTypeExtractionUseCase(planExtraction, typeExtractor);
        var createClasses = new CreateClassesUseCase();
        var planClasses = new PlanClassFilesUseCase(createClasses);
        var applyEdits = ApplyFileEditsUseCase.Create();
        var workflow = new BatchOrchestrator(planChanges, planEnums, planTypes, planClasses, applyEdits);
        var parser = new BatchYamlParser();
        var inspectSource = new InspectSourceUseCase();
        return new BatchCommand(workflow, parser, inspectSource);
    }

    private int RunFile(string path, bool preview, WriteSummary? summary)
    {
        var batchPath = Path.GetFullPath(path);
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
        using var reader = new StreamReader(batchPath, encoding, detectEncodingFromByteOrderMarks: false);

        var batch = parser.Parse(reader.ReadLine);
        if (batch.Error.Length > 0)
        {
            Console.Error.WriteLine(batch.Error);
            return 1;
        }

        var batchDirectory = Path.GetDirectoryName(batchPath);
        if (batchDirectory == null)
        {
            Console.Error.WriteLine("Choose a batch file inside a directory.");
            return 1;
        }

        return RunAndReport(workflow, batch.Steps, batchDirectory, preview, summary);
    }

    internal static int RunAndReport(
        BatchOrchestrator workflow,
        IReadOnlyList<IFileEditRequest> steps,
        string batchDirectory,
        bool preview,
        WriteSummary? summary)
    {
        var result = workflow.Orchestrate(steps, preview, batchDirectory);
        var report = summary?.FormatSteps(result, steps);
        return FileEditReport.Print(result, batchDirectory, preview, report);
    }
}
