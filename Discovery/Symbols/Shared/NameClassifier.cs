using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Discovery.Symbols;

public class NameClassifier(SymbolBinding binding)
{
    private const int MaxLineLength = 100;

    public string Classify(SyntaxToken token)
    {
        if (token.Parent is SimpleNameSyntax name)
            return binding.Invocation(name) == null ? "Use" : "Call";

        if (token.Parent is VB.SimpleNameSyntax vb)
        {
            var expression = vb.Parent switch
            {
                VB.MemberAccessExpressionSyntax member when member.Name == vb => (SyntaxNode)member,
                _ => vb
            };
            var invoked = expression.Parent is VB.InvocationExpressionSyntax invocation && invocation.Expression == expression;
            var call = invoked || expression.Parent is VB.CallStatementSyntax;

            return call ? "Call" : "Use";
        }

        return token.Parent switch
        {
            BaseTypeDeclarationSyntax or BaseMethodDeclarationSyntax or PropertyDeclarationSyntax or
                EventDeclarationSyntax or VariableDeclaratorSyntax or ParameterSyntax or TypeParameterSyntax or
                DelegateDeclarationSyntax or LocalFunctionStatementSyntax or SingleVariableDesignationSyntax or
                EnumMemberDeclarationSyntax or ForEachStatementSyntax or CatchDeclarationSyntax => "Definition",
            VB.TypeStatementSyntax or VB.MethodStatementSyntax or VB.ModifiedIdentifierSyntax or
                VB.PropertyStatementSyntax or VB.EnumStatementSyntax or VB.EnumMemberDeclarationSyntax or
                VB.DelegateStatementSyntax or VB.EventStatementSyntax or VB.TypeParameterSyntax => "Definition",
            _ => "Use"
        };
    }

    public SourceMatch Create(SyntaxToken token, string kind, SyntaxTree tree, bool snippets)
    {
        var span = token
            .GetLocation()
            .GetLineSpan();
        var index = span.StartLinePosition.Line;
        var caller = FindCaller(token, tree, kind);
        var snippet = snippets ? Snippet(tree, index) : null;

        return new SourceMatch
        {
            Kind = kind,
            Method = caller,
            Path = tree.FilePath,
            Line = index + 1,
            Snippet = snippet
        };
    }

    private string? FindCaller(SyntaxToken token, SyntaxTree tree, string kind)
    {
        if (kind == "Definition" && tree is Microsoft.CodeAnalysis.VisualBasic.VisualBasicSyntaxTree)
            return null;

        return token.Parent
            ?.Ancestors()
            .Select(Enclosing)
            .FirstOrDefault(value => value != null);
    }

    private string? Enclosing(SyntaxNode node)
    {
        return node switch
        {
            MethodDeclarationSyntax method => method.Identifier.ValueText,
            VB.MethodBlockSyntax method => method.SubOrFunctionStatement.Identifier.ValueText,
            _ => null
        };
    }

    private string? Snippet(SyntaxTree tree, int index)
    {
        var line = tree.GetText().Lines[index];

        if (line.Span.Length > MaxLineLength)
            return null;

        var text = line.ToString();
        var containsQuote = text.IndexOfAny(['"', '\'']) >= 0;
        var containsComment = text.Contains("//") || text.Contains("/*") || text.Contains("*/");

        if (containsQuote || containsComment)
            return null;

        var root = tree.GetRoot();
        var unsafeLine = root
            .DescendantTrivia(line.Span)
            .Any(item =>
                item.IsKind(SyntaxKind.MultiLineCommentTrivia) ||
                item.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
                item.RawKind == (int)Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.CommentTrivia);

        return unsafeLine ? null : text.Trim();
    }
}
