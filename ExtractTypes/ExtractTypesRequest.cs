using EditBear.FileEdits;

namespace EditBear.ExtractTypes;

internal class ExtractTypesRequest : IFileEditRequest
{
    public string SourcePath { get; set; } = string.Empty;
    public List<string> TypeNames { get; set; } = [];
    public bool ExtractAll { get; set; }
}
