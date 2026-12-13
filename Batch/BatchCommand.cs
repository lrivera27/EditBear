using System.Text;
using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.Batch;

internal class BatchCommand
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
                return new InteractiveBatchSession().Run(summary != null);
            }

            var batchPath = Path.GetFullPath(arguments[1]);
            var batchDirectory = Path.GetDirectoryName(batchPath)!;
            var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
            using var reader = new StreamReader(batchPath, encoding, detectEncodingFromByteOrderMarks: false);

            var parser = new BatchYamlParser();
            if (!parser.TryParse(reader.ReadLine, out var steps, out var error))
            {
                Console.Error.WriteLine(error);
                return 1;
            }

            return RunAndReport(steps, batchDirectory, arguments[2] == "--preview", summary);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Could not read the batch or resolve its paths. {exception.Message}");
            return 1;
        }
    }

    internal static int RunAndReport(
        IReadOnlyList<IFileEditRequest> steps,
        string batchDirectory,
        bool preview,
        WriteSummary? summary)
    {
        var result = new BatchOrchestrator().Orchestrate(steps, preview, batchDirectory);
        return FileEditReport.Print(result, batchDirectory, preview, summary?.FormatSteps(result, steps));
    }
}
