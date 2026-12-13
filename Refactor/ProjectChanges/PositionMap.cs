using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactor;

internal class PositionMap
{
    private readonly List<TextChange> _changes;
    private readonly List<int> _starts = [];
    private readonly List<int> _offsets = [0];

    public PositionMap(List<TextChange> changes)
    {
        _changes = changes.OrderBy(change => change.Span.Start).ToList();
        foreach (var change in _changes)
        {
            _starts.Add(change.Span.Start);
            _offsets.Add(_offsets[^1] + (change.NewText?.Length ?? 0) - change.Span.Length);
        }
    }

    public int Translate(int position)
    {
        var index = _starts.BinarySearch(position);
        if (index >= 0)
        {
            var change = _changes[index];
            if (change.NewText?.Length == 0)
            {
                return -1;
            }

            return position + _offsets[change.Span.IsEmpty ? index + 1 : index];
        }

        var next = ~index;
        if (next > 0 && position < _changes[next - 1].Span.End)
        {
            return -1;
        }

        return position + _offsets[next];
    }
}
