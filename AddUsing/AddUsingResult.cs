using EditBear.FileEdits;

namespace EditBear.AddUsing;

internal class AddUsingResult
{
    public FileEditResult Files { get; set; } = new();
    public string Namespace { get; set; } = string.Empty;

    public static AddUsingResult Failure(string error)
    {
        return new AddUsingResult { Files = new FileEditResult { Error = error } };
    }
}
