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
        {
            return binding.Invocation(name) == null ? "Use" : "Call";
        }

        if (token.Parent is VB.SimpleNameSyntax vb)
        {
            var expression = vb.Parent is VB.MemberAccessExpressionSyntax member && member.Name == vb ? (SyntaxNode)member : vb;
            var call = expression.Parent is VB.InvocationExpressionSyntax invocation && invocation.Expression == expression ||
                expression.Parent is VB.CallStatementSyntax;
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

    public NameHit Create(SyntaxToken token, string kind, SyntaxTree tree, bool snippets)
    {
        var span = token.GetLocation().GetLineSpan();
        var index = span.StartLinePosition.Line;
        var caller = kind == "Definition" && tree is Microsoft.CodeAnalysis.VisualBasic.VisualBasicSyntaxTree ? null : token.Parent?.Ancestors().Select(Enclosing).FirstOrDefault(value => value != null);
        var snippet = snippets ? Snippet(tree, index) : null;
        return new NameHit
        {
            Kind = kind,
            Caller = caller,
            File = tree.FilePath,
            Line = index + 1,
            Snippet = snippet
        };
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
        {
            return null;
        }

        var text = line.ToString();
        if (text.IndexOfAny(['"', '\'']) >= 0 || text.Contains("//") || text.Contains("/*") || text.Contains("*/"))
        {
            return null;
        }

        var root = tree.GetRoot();
        var unsafeLine = root.DescendantTrivia(line.Span).Any(item =>
            item.IsKind(SyntaxKind.MultiLineCommentTrivia) ||
            item.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
            item.RawKind == (int)Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.CommentTrivia);
        return unsafeLine ? null : text.Trim();
    }
}
