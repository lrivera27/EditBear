using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Movement;

public class CallerUpdates(MovementCompiler compiler)
{
    public string? Plan(
        MethodDeclarationSyntax method,
        ClassDeclarationSyntax destination,
        TextChange insert,
        MovementPlan plan)
    {
        if (!method.Modifiers.Any(SyntaxKind.StaticKeyword))
        {
            return "Choose a static method.";
        }

        var source = method.SyntaxTree;
        var target = destination.SyntaxTree;
        var trees = compiler.Scan(Environment.CurrentDirectory).ToDictionary(path => path, compiler.Read, StringComparer.OrdinalIgnoreCase);
        if (!trees.ContainsKey(source.FilePath) || !trees.ContainsKey(target.FilePath)
            || Directory.EnumerateFiles(Environment.CurrentDirectory, "*.csproj").Skip(1).Any())
        {
            return "Choose one project containing both classes.";
        }

        trees[source.FilePath] = source;
        trees[target.FilePath] = target;
        var compilation = compiler.Compile("Movement", trees.Values, []);
        var failure = compiler.Check(compilation);
        if (failure != null)
        {
            return failure;
        }

        var model = compilation.GetSemanticModel(source);
        var selected = model.GetDeclaredSymbol(method);
        if (selected == null)
        {
            return "Cannot bind method.";
        }

        var imports = new HashSet<string>();
        var problem = Dependencies(method, model, selected, imports);
        if (problem != null)
        {
            return problem;
        }

        var name = destination.Identifier.Text;
        var space = compiler.NamespaceOf(destination);
        var original = selected.ContainingNamespace.IsGlobalNamespace ? "" : selected.ContainingNamespace.ToDisplayString();
        var owner = space == original ? name : space == "" ? $"global::{name}" : $"global::{space}.{name}";
        var updated = compilation;
        foreach (var tree in trees.Values.OrderBy(tree => tree == target ? 0 : tree == source ? 2 : 1))
        {
            var changes = new List<TextChange>();
            var current = compilation.GetSemanticModel(tree);
            var error = UpdateCalls(current, selected, owner, changes);
            if (error != null)
            {
                return error;
            }

            if (tree == source)
            {
                changes.Add(new TextChange(method.FullSpan, ""));
            }

            if (tree == target)
            {
                var prefix = RequiredImports(target, imports, space);
                changes.Add(new TextChange(new TextSpan(0, 0), prefix));
                changes.Add(insert);
            }

            if (changes.Count == 0)
            {
                continue;
            }

            var next = tree.GetText().WithChanges(changes);
            var replacement = tree.WithChangedText(next);
            plan.Replace(tree.FilePath, tree.ToString(), next.ToString());
            updated = updated.ReplaceSyntaxTree(tree, replacement);
        }

        var diagnostics = compiler.Check(updated);
        if (diagnostics != null)
        {
            return diagnostics;
        }

        var changed = updated.SyntaxTrees.Single(tree => tree.FilePath == target.FilePath);
        var moved = changed.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(item => item.Identifier.ValueText == selected.Name && item.Parent is ClassDeclarationSyntax type && type.Identifier.Text == name);
        var newModel = updated.GetSemanticModel(changed);
        var previous = Bindings(method, model);
        var currentBindings = Bindings(moved, newModel);
        return previous.SequenceEqual(currentBindings) ? null : "The moved method has different dependencies.";
    }

    private IEnumerable<string> Bindings(MethodDeclarationSyntax method, SemanticModel model)
    {
        foreach (var name in method.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var symbol = model.GetSymbolInfo(name).Symbol;
            yield return symbol?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ?? "";
        }
    }

    private string? Dependencies(
        MethodDeclarationSyntax method,
        SemanticModel model,
        IMethodSymbol selected,
        HashSet<string> imports)
    {
        foreach (var name in method.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var symbol = model.GetSymbolInfo(name).Symbol;
            if (symbol == null || symbol is ILocalSymbol or IParameterSymbol or ITypeParameterSymbol)
            {
                continue;
            }

            var owned = SymbolEqualityComparer.Default.Equals(selected.ContainingType, symbol.ContainingType);
            if (owned && symbol.DeclaredAccessibility == Accessibility.Private)
            {
                return "Cannot move a private dependency.";
            }

            if (owned && !symbol.IsStatic)
            {
                return "Cannot move an instance dependency.";
            }

            var qualified = name.Parent is QualifiedNameSyntax qualifiedName && qualifiedName.Right == name
                || name.Parent is MemberAccessExpressionSyntax access && access.Name == name;
            if (qualified || name.IsVar || symbol is not INamedTypeSymbol type || type.ContainingNamespace.IsGlobalNamespace)
            {
                continue;
            }

            var space = type.ContainingNamespace.ToDisplayString();
            imports.Add(space);
        }

        return null;
    }

    private string RequiredImports(SyntaxTree tree, HashSet<string> imports, string space)
    {
        var existing = tree.GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>()
            .Where(item => item.Alias == null).Select(item => item.Name?.ToString());
        imports.Remove(space);
        var newline = compiler.Newline(tree.ToString());
        return string.Concat(imports.Where(item => !existing.Contains(item)).Select(item => $"using {item};{newline}"));
    }

    private string? UpdateCalls(
        SemanticModel model,
        IMethodSymbol selected,
        string owner,
        List<TextChange> changes)
    {
        var root = model.SyntaxTree.GetRoot();
        foreach (var name in root.DescendantNodes().OfType<SimpleNameSyntax>().Where(item => item.Identifier.ValueText == selected.Name))
        {
            var info = model.GetSymbolInfo(name);
            var candidates = info.CandidateSymbols.Any(symbol => SymbolEqualityComparer.Default.Equals(symbol.OriginalDefinition, selected));
            var expression = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? (ExpressionSyntax)access : name;
            var call = expression.Parent as InvocationExpressionSyntax;
            var direct = call != null && call.Expression == expression;
            if (candidates)
            {
                return direct && call != null && model.GetTypeInfo(call).Type?.TypeKind == TypeKind.Dynamic
                    ? "Cannot update dynamic calls." : "Cannot update ambiguous references.";
            }

            if (!SymbolEqualityComparer.Default.Equals(info.Symbol?.OriginalDefinition, selected))
            {
                continue;
            }

            if (!direct || name.Ancestors().OfType<MethodDeclarationSyntax>().Any(item => item == selected.DeclaringSyntaxReferences[0].GetSyntax()))
            {
                return "Only direct external calls are supported.";
            }

            var span = TextSpan.FromBounds(expression.SpanStart, name.SpanStart);
            var prefix = root.SyntaxTree.GetText().ToString(span);
            if (prefix.Contains('/'))
            {
                return "Cannot replace a comment inside a qualifier.";
            }

            changes.Add(new TextChange(span, owner + "."));
        }

        return null;
    }
}
