using System.Collections.ObjectModel;

namespace EditBear.Editing;

public class EditGroupResult
{
    public List<EditStep> Steps { get; set; } = [];
    public IReadOnlyDictionary<int, int> ReplacementTotals { get; set; } = ReadOnlyDictionary<int, int>.Empty;
}
