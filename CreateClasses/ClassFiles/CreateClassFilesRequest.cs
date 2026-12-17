namespace EditBear.CreateClasses;

internal class CreateClassFilesRequest
{
    public string DirectoryPath { get; set; } = string.Empty;
    public string Namespace { get; set; } = string.Empty;
    public List<ClassDefinition> Classes { get; set; } = [];
}
