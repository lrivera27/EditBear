namespace EditBear.Discovery;

public interface IFileSearch
{
    string ScanPath { get; }
    SourceScope ScanScope { get; }
    bool ExcludeTests { get; }
}
