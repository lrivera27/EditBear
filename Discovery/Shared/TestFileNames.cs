namespace EditBear.Discovery;

public class TestFileNames
{
    public bool IsTestDirectory(string name)
    {
        var suffix = name[(name.LastIndexOf('.') + 1)..];

        return suffix.ToLowerInvariant() is "test" or "tests" or "unittest" or "unittests";
    }

    public bool IsTestFile(FileInfo file)
    {
        var name = Path.GetFileNameWithoutExtension(file.Name);

        return IsTestDirectory(name) || name.EndsWith("Tests", StringComparison.Ordinal)
            || name.EndsWith("Test", StringComparison.Ordinal);
    }
}
