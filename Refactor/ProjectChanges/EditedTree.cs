using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactor;

internal class EditedTree(SyntaxTree original)
{
    private SyntaxTree _current = original;
    private string? _text;

    public SyntaxTree Original { get; } = original;
    public string Text => _text ??= _current.GetText().ToString();

    // Method errors already identify the source. Restore the path for project diagnostics and later steps
    public SyntaxTree Updated => _current.FilePath == Original.FilePath ? _current : _current.WithFilePath(Original.FilePath);

    public SyntaxTree Parse(string text)
    {
        // Method selection and verification can share a tree only for this exact version
        if (ReferenceEquals(text, _text))
        {
            return _current;
        }

        var originalText = Original.GetText();
        var source = SourceText.From(text, originalText.Encoding, originalText.ChecksumAlgorithm);
        var options = (CSharpParseOptions)Original.Options;
        _current = CSharpSyntaxTree.ParseText(source, options);
        _text = text;
        return _current;
    }

    public void Apply(List<TextChange> changes)
    {
        var source = Original.GetText();
        var updated = source.WithChanges(changes);

        // Keep incremental parsing for sparse changes. Dense edits leave many short text segments
        const int minimumChanges = 512;
        const int maximumCharactersPerChange = 256;
        if (changes.Count < minimumChanges || source.Length > (long)changes.Count * maximumCharactersPerChange)
        {
            _current = Original.WithChangedText(updated);
            _text = null;
            return;
        }

        var content = updated.ToString();
        Parse(content);
    }
}
