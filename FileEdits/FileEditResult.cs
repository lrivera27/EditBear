namespace EditBear.FileEdits;

public class FileEditResult
{
    public List<string> FilePaths { get; set; } = [];
    public List<string> ChangedFilePaths { get; set; } = [];
    internal List<string> FailedSourceWrites { get; set; } = [];
    public string Error { get; set; } = string.Empty;
    public bool Succeeded => Error.Length == 0;
}
