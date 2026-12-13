using System.Text;
using EditBear.FileEdits;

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
        return Report(result, batchDirectory, preview, summary?.FormatSteps(result, steps));
    }

    internal static int Report(
        FileEditResult result,
        string batchDirectory,
        bool preview,
        string? summary = null,
        string? verification = null)
    {
        var label = preview ? "Would change" : "Changed";
        var paths = result.ChangedFilePaths.Select(file => Path.GetRelativePath(batchDirectory, file));
        if (!preview && summary != null)
        {
            paths = WriteSummary.GroupPaths(paths);
        }

        foreach (var path in paths)
        {
            Console.WriteLine($"{label} {path}");
        }

        if (!result.Succeeded)
        {
            Console.Error.WriteLine(result.Error);
            return 1;
        }

        if (!preview)
        {
            Console.WriteLine(summary ?? verification ?? VerificationSummary(result.ChangedFilePaths.Count));
        }

        return 0;
    }

    internal static string VerificationSummary(int count)
    {
        var noun = count == 1 ? "file" : "files";
        return $"Verified {count} written {noun} against the plan.";
    }
}
