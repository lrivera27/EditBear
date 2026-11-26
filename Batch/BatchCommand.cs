using System.Text;
using EditBear.ExtractEnums;

namespace EditBear.Batch;

internal class BatchCommand
{
    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 3 || arguments[2] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine("Usage: batch edits.yaml --preview|--apply");
            return 1;
        }

        try
        {
            var batchPath = Path.GetFullPath(arguments[1]);
            var batchDirectory = Path.GetDirectoryName(batchPath)!;
            var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
            using var reader = new StreamReader(batchPath, encoding, detectEncodingFromByteOrderMarks: false);

            var parser = new BatchYamlParser();
            if (!parser.TryParse(reader, out var steps, out var error))
            {
                Console.Error.WriteLine(error);
                return 1;
            }

            foreach (var step in steps)
            {
                step.SourcePath = Path.GetFullPath(step.SourcePath, batchDirectory);
            }

            var request = new ExtractEnumBatchRequest
            {
                Steps = steps,
                Preview = arguments[2] == "--preview",
            };

            var useCase = new ExtractEnumsUseCase();
            var result = useCase.Execute(request);
            var label = request.Preview ? "Would change" : "Changed";
            foreach (var file in result.ChangedFilePaths)
            {
                Console.WriteLine($"{label} {Path.GetRelativePath(batchDirectory, file)}");
            }

            if (!result.Succeeded)
            {
                Console.Error.WriteLine(result.Error);
                return 1;
            }

            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Could not read the batch or resolve its paths. {exception.Message}");
            return 1;
        }
    }
}
