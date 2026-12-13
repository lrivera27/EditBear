using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class EditSourceResult
{
    public List<EditSourceRequest> Requests { get; set; } = [];
    public FileEditResult Files { get; set; } = new();

    public static EditSourceResult Failure(string error)
    {
        return new EditSourceResult { Files = new FileEditResult { Error = error } };
    }
}
