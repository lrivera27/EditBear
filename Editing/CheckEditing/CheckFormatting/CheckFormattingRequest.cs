using EditBear.Writing;

namespace EditBear.Editing;

public class CheckFormattingRequest
{
    public bool Enabled { get; set; }
    public List<SourceChange> Changes { get; set; } = [];
}
