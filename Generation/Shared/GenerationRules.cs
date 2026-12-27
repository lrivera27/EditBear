using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Generation;

public class GenerationRules
{
    public bool ClassName(string name) =>
        name.Length > 0 && char.IsUpper(name[0]) && SyntaxFacts.IsValidIdentifier(name);

    public bool NamespaceName(string name) =>
        name
            .Split('.')
            .All(part => SyntaxFacts.IsValidIdentifier(part) && SyntaxFacts.GetKeywordKind(part) == SyntaxKind.None);

    public string ParameterName(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    public string Escape(string name) => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

    public string Newline(string source) => source.Contains("\r\n") ? "\r\n" : "\n";

    public bool Reserved(string name)
    {
        var extension = name.IndexOf('.');
        var stem = extension < 0 ? name : name[..extension];
        var upper = stem.ToUpperInvariant();
        var device = upper is "CON" or "PRN" or "AUX" or "NUL";
        var port = upper.Length == 4 && upper[..3] is "COM" or "LPT" && "123456789¹²³".Contains(upper[3]);

        return device || port;
    }
}
