using System.Text;
using EditBear.FileEdits;

namespace EditBear.CreateClasses;

internal class WriteClassFilesUseCase
{
    private static readonly Encoding SourceEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public FileEditResult Execute(PlannedClassFiles plan)
    {
        var result = new FileEditResult();
        var currentPath = plan.DirectoryPath;
        try
        {
            var directoryError = PlanClassFilesUseCase.ValidateDirectory(plan.DirectoryPath);
            if (directoryError.Length > 0)
            {
                result.Error = directoryError;
                return result;
            }

            Directory.CreateDirectory(plan.DirectoryPath);
            foreach (var destination in plan.Destinations)
            {
                currentPath = destination;
                NewFileWriter.Write(destination, plan.Sources[destination], SourceEncoding);
                result.FilePaths.Add(destination);
                result.ChangedFilePaths.Add(destination);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            result.Error = $"Could not create class files at '{currentPath}'. {exception.Message}";
        }

        return result;
    }
}
