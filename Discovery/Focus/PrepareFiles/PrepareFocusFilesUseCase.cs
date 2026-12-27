namespace EditBear.Discovery;

public class PrepareFocusFilesUseCase(TestFileNames testFileNames)
    : IUseCase<PrepareFocusFilesRequest, IEnumerable<FocusFile>>
{
    public Result<IEnumerable<FocusFile>> Execute(PrepareFocusFilesRequest request)
    {
        try
        {
            // Reject a linked root before enumerating its contents
            if (request.Directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return new Result<IEnumerable<FocusFile>>.Failure("Choose a directory without a link.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new Result<IEnumerable<FocusFile>>.Failure($"Could not read source. {error.Message}");
        }

        // Classify sources in discovery order as the scanner requests each batch
        var sources = request.Files
            .Where(file => file.Name.HasSourceFileExtension())
            .Select(file => new FocusFile { Path = file.FullName, IsTest = IsTest(file, request.Directory) });

        return new Result<IEnumerable<FocusFile>>.Success(sources);
    }

    private bool IsTest(FileInfo file, DirectoryInfo root)
    {
        if (testFileNames.IsTestFile(file))
            return true;

        for (var folder = file.Directory; folder != null; folder = folder.Parent)
        {
            if (testFileNames.IsTestDirectory(folder.Name))
                return true;

            if (folder.FullName == root.FullName)
                break;
        }

        return false;
    }
}
