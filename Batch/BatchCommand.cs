using System.Text;
using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;

namespace EditBear.Batch;

internal class BatchCommand
{
    public int Run(IReadOnlyList<string> arguments)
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
                return new InteractiveBatchCommand().Run();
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

            return RunAndReport(steps, batchDirectory, arguments[2] == "--preview");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Could not read the batch or resolve its paths. {exception.Message}");
            return 1;
        }
    }

    internal static FileEditResult RunSteps(
        IReadOnlyList<IFileEditRequest> steps,
        string batchDirectory,
        bool preview)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case EditSourceRequest edit:
                    edit.SourcePath = Path.GetFullPath(edit.SourcePath, batchDirectory);
                    break;
                case ExtractEnumsRequest extraction:
                    extraction.SourcePath = Path.GetFullPath(extraction.SourcePath, batchDirectory);
                    break;
                case ExtractTypesRequest extraction:
                    extraction.SourcePath = Path.GetFullPath(extraction.SourcePath, batchDirectory);
                    break;
                case CreateClassFilesRequest creation:
                    creation.DirectoryPath = Path.GetFullPath(creation.DirectoryPath, batchDirectory);
                    break;
            }
        }

        return new BatchOrchestrator().Orchestrate(steps, preview);
    }

    internal static int RunAndReport(IReadOnlyList<IFileEditRequest> steps, string batchDirectory, bool preview)
    {
        var result = RunSteps(steps, batchDirectory, preview);
        return Report(result, batchDirectory, preview);
    }

    internal static int Report(FileEditResult result, string batchDirectory, bool preview, string verification = "")
    {
        var label = preview ? "Would change" : "Changed";
        foreach (var file in result.ChangedFilePaths)
        {
            Console.WriteLine($"{label} {Path.GetRelativePath(batchDirectory, file)}");
        }

        if (!result.Succeeded)
        {
            Console.Error.WriteLine(result.Error);
            return 1;
        }

        if (!preview)
        {
            Console.WriteLine(verification.Length > 0 ? verification : VerificationSummary(result.ChangedFilePaths.Count));
        }

        return 0;
    }

    internal static string VerificationSummary(int count)
    {
        var noun = count == 1 ? "file" : "files";
        return $"Verified {count} written {noun} against the plan.";
    }
}
