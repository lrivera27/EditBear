using EditBear.FileEdits;

namespace EditBear.CreateClasses;

internal class CreateClassFilesRequest : IFileEditRequest
{
    public string DirectoryPath { get; set; } = string.Empty;
    public string Namespace { get; set; } = string.Empty;
    public CreateClassesRequest Classes { get; set; } = new();
}
