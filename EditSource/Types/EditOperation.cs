namespace EditBear.EditSource;

internal enum EditOperation
{
    Replace,
    ReplaceComment,
    Between,
    Body,
    AddMethod,
    Properties,
    AddDependency,
    Rename,
    Extract,
    ExtractLines,
    Before,
    After,
}
