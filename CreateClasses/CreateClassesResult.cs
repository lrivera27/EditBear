namespace EditBear.CreateClasses;

public class CreateClassesResult
{
    public List<string> Classes { get; set; } = [];
    public string Error { get; set; } = string.Empty;
    public bool Succeeded => Error.Length == 0;
}
