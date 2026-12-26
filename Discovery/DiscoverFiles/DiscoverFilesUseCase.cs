namespace EditBear.Discovery;

public class DiscoverFilesUseCase(TestFileNames testFileNames)
{
    private readonly FileTraversal traversal = new(testFileNames);

    public IEnumerable<FileInfo> Execute(DirectoryInfo directory, SourceScope scope, bool excludeTests = false)
    {
        return traversal.Enumerate(directory, scope, excludeTests);
    }
}
