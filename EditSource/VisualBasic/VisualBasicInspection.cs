using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class VisualBasicInspection
{
    public bool IsModule { get; set; }
    public IEnumerable<SourceEditContent> Sections { get; set; } = [];
}
