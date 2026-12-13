using System.Text.RegularExpressions;
using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactor;

internal class ExtractInterfaceUseCase
{
    public string Execute(RefactorProject project, ExtractInterfaceRequest request)
    {
        var tree = project.Find(request.Source);
        if (tree == null)
        {
            return "Choose an existing C# class in the selected directory.";
        }

        var root = tree.GetCompilationUnitRoot();
        var candidates = root.Members.OfType<BaseNamespaceDeclarationSyntax>()
            .SelectMany(item => item.Members.OfType<ClassDeclarationSyntax>())
            .Where(item => item.Modifiers.Any(SyntaxKind.PublicKeyword)).ToList();
        if (candidates is not [var model] || model.Parent is not BaseNamespaceDeclarationSyntax scope
            || model.Modifiers.Any(token => token.IsKind(SyntaxKind.StaticKeyword) || token.IsKind(SyntaxKind.PartialKeyword)))
        {
            return "Choose one public, nonpartial instance class in a namespace.";
        }

        var name = request.Name;
        if (!Regex.IsMatch(name, @"\A[A-Z][A-Za-z0-9_]*\z")
            || root.DescendantTokens().Any(token => token.ValueText == name && token.IsKind(SyntaxKind.IdentifierToken)))
        {
            return "Choose an unused interface name starting with an uppercase letter.";
        }

        var modelSource = tree.GetText().ToString();
        var newline = FileContent.GetLineBreak(modelSource);
        var members = ContractMembers(model, newline);
        if (members.Count == 0)
        {
            return "Choose a class with public instance methods, properties, events or indexers.";
        }

        var directory = Path.GetDirectoryName(tree.FilePath);
        if (directory == null)
        {
            return "Choose an existing C# class in the selected directory.";
        }

        var destination = Path.Combine(directory, name + ".cs");
        var source = InterfaceSource(root, scope, model, name, members, newline);
        var error = project.Generate(tree.FilePath, destination, source);
        if (error.Length > 0)
        {
            return error;
        }

        return ImplementContract(project, model, name);
    }

    private static List<string> ContractMembers(ClassDeclarationSyntax model, string newline)
    {
        var members = new List<string>();
        foreach (var member in model.Members)
        {
            if (!member.Modifiers.Any(SyntaxKind.PublicKeyword) || member.Modifiers.Any(SyntaxKind.StaticKeyword))
            {
                continue;
            }

            var declaration = Contract(member);
            if (declaration.Length > 0)
            {
                var indented = SourceIndentation.Apply(declaration, "    ", newline);
                members.Add(indented);
            }
        }
        return members;
    }

    private static string InterfaceSource(
        CompilationUnitSyntax root,
        BaseNamespaceDeclarationSyntax scope,
        ClassDeclarationSyntax model,
        string name,
        List<string> members,
        string newline)
    {
        var lines = root.Usings.Where(item => item.GlobalKeyword.RawKind == 0).Select(item => item.ToString()).ToList();
        if (lines.Count > 0)
        {
            lines.Add(string.Empty);
        }

        lines.Add($"namespace {scope.Name};");
        var localUsings = scope.Usings.Select(item => item.ToString());
        lines.AddRange(localUsings);
        lines.Add(string.Empty);
        lines.Add($"public interface {name}{model.TypeParameterList}");
        var constraints = model.ConstraintClauses.Select(clause => "    " + clause);
        lines.AddRange(constraints);
        lines.Add("{");
        lines.AddRange(members);
        lines.Add("}");
        return string.Join(newline, lines) + newline;
    }

    private static string ImplementContract(RefactorProject project, ClassDeclarationSyntax model, string name)
    {
        var parameters = model.TypeParameterList;
        var typeArguments = string.Empty;
        if (parameters != null)
        {
            var names = parameters.Parameters.Select(item => item.Identifier.Text);
            typeArguments = $"<{string.Join(", ", names)}>";
        }

        var position = model.BaseList?.Span.End ?? model.ParameterList?.Span.End ?? parameters?.Span.End ?? model.Identifier.Span.End;
        var separator = model.BaseList == null ? " : " : ", ";
        var changes = new SourceChanges();
        changes.Insert(model.SyntaxTree, position, separator + name + typeArguments);
        return project.Change(changes);
    }

    private static string Contract(MemberDeclarationSyntax member)
    {
        switch (member)
        {
            case MethodDeclarationSyntax method:
                var signature = method.WithModifiers(default).WithAttributeLists(default).WithBody(null).WithExpressionBody(null);
                var semicolon = SyntaxFactory.Token(SyntaxKind.SemicolonToken);
                return signature.WithSemicolonToken(semicolon).WithoutTrivia().NormalizeWhitespace().ToString();
            case PropertyDeclarationSyntax property:
                return Property(property, property.Identifier.Text, property.ExpressionBody != null);
            case IndexerDeclarationSyntax indexer:
                return Property(indexer, "this" + indexer.ParameterList, indexer.ExpressionBody != null);
            case EventDeclarationSyntax declared:
                return $"event {declared.Type} {declared.Identifier};";
            case EventFieldDeclarationSyntax field:
                var events = field.Declaration.Variables.Select(item => $"event {field.Declaration.Type} {item.Identifier};");
                return string.Join("\n", events);
            default:
                return string.Empty;
        }
    }

    private static string Property(BasePropertyDeclarationSyntax property, string name, bool expression)
    {
        var accessors = "get;";
        if (!expression && property.AccessorList is { } list)
        {
            var visible = list.Accessors.Where(item => item.Modifiers.Count == 0).Select(item => item.Keyword.Text + ";");
            accessors = string.Join(" ", visible);
        }

        return $"{property.Type} {name} {{ {accessors} }}";
    }
}
