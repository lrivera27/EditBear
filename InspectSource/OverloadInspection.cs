using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using VisualBasic = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.InspectSource;

internal static class OverloadInspection
{
    public const string Usage = "Use inspect File.cs --overloads Read or --overloads Store.Read without parameter types.";

    public static SourceEditContent Inspect(string source, string name, bool visualBasic)
    {
        var normalized = visualBasic ? name.ToUpperInvariant() : name;
        var selector = new MethodSelector(normalized);
        if (selector.HasSignature || selector.HasPattern || string.IsNullOrWhiteSpace(selector.Method)
            || selector.Owner is "" || name.StartsWith("--", StringComparison.Ordinal))
        {
            return new SourceEditContent { Error = Usage };
        }

        if (visualBasic)
        {
            return InspectVisualBasic(source, selector, name);
        }

        var result = CSharpMethod.Parse(source, allowDirectives: true);
        if (result.Node is not { } unit)
        {
            return new SourceEditContent { Error = result.Error };
        }

        var candidates = CSharpMethod.Candidates(unit, selector);
        return Describe(candidates, name);
    }

    private static SourceEditContent InspectVisualBasic(string source, MethodSelector selector, string name)
    {
        var parsed = VisualBasicMethod.Parse(source);
        if (parsed.Node is not { } root)
        {
            return new SourceEditContent { Error = parsed.Error };
        }

        var methods = VisualBasicMethod.Candidates(root, selector, requireBody: false);
        return Describe(methods, name);
    }

    private static SourceEditContent Describe(IEnumerable<SyntaxNode> methods, string name)
    {
        const int maximumCharacters = 4096;
        var signatures = new List<string>();
        var sections = new List<string>();
        var headerSize = 0;
        var bodySize = 0;
        foreach (var method in methods)
        {
            var declaration = method.Parent is VisualBasic.MethodBlockBaseSyntax block ? block : method;
            var line = declaration.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            var signature = method is MethodDeclarationSyntax csharp
                ? CSharpMethod.QualifiedName(csharp)
                : VisualBasicMethod.QualifiedName((VisualBasic.MethodBaseSyntax)method);
            var heading = $"L{line} {signature}";
            headerSize += heading.Length + Environment.NewLine.Length;
            if (headerSize > maximumCharacters)
            {
                return new SourceEditContent { Error = "Too many signatures for --overloads. Qualify the type or use the file outline." };
            }

            signatures.Add(heading);
            bodySize += declaration.Span.Length + Environment.NewLine.Length;
            if (bodySize + headerSize <= maximumCharacters)
            {
                var body = declaration.ToString();
                sections.Add(heading);
                sections.Add(body);
            }
        }

        if (signatures.Count == 0)
        {
            return new SourceEditContent { Error = $"No declarations for --overloads '{name}'." + MethodSelector.OutlineHint };
        }

        // Show either all bodies or just the exact selectors. A partial set could hide the desired overload
        if (headerSize + bodySize > maximumCharacters)
        {
            signatures.Insert(0, "Showing signatures only. Inspect a selector below for its body.");
            sections = signatures;
        }

        return new SourceEditContent { RemainingSource = string.Join(Environment.NewLine, sections) };
    }
}
