using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.MoveMethod;

internal class StaticMethodMove(CompilationSnapshot original, MethodDeclarationSyntax method, ClassDeclarationSyntax target)
{
    public string Plan(RefactorProject project, string insertion)
    {
        var source = original.GetSemanticModel(method.SyntaxTree);
        var destination = original.GetSemanticModel(target.SyntaxTree);
        if (source.GetDeclaredSymbol(method) is not { IsExtensionMethod: false } selected
            || selected.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal)
            || destination.GetDeclaredSymbol(target) is not { } owner)
        {
            return "Choose a public or internal static method that is not an extension method.";
        }

        var imports = new SortedSet<string>(StringComparer.Ordinal);
        var dependencyError = CollectImports(source, destination, selected, owner, imports);
        if (dependencyError.Length > 0)
        {
            return dependencyError;
        }

        var changes = new SourceChanges();
        var callerError = UpdateCalls(selected, owner, changes);
        if (callerError.Length > 0)
        {
            return callerError;
        }

        changes.Add(method.SyntaxTree, method.FullSpan, string.Empty);
        var updated = AddImports(insertion, imports);
        changes.Replace(target.SyntaxTree, updated);
        var changeError = project.Change(changes);
        if (changeError.Length > 0)
        {
            return changeError;
        }

        var validation = project.Validate();
        if (validation.Length > 0)
        {
            return validation;
        }

        return VerifyBindings(project, selected);
    }

    private string CollectImports(
        SemanticModel source,
        SemanticModel destination,
        IMethodSymbol selected,
        INamedTypeSymbol owner,
        SortedSet<string> imports)
    {
        var available = destination.GetImportScopes(target.OpenBraceToken.Span.End)
            .SelectMany(scope => scope.Imports).Select(item => item.NamespaceOrType).OfType<INamespaceSymbol>()
            .Select(item => item.ToDisplayString()).ToHashSet(StringComparer.Ordinal);
        for (var scope = owner.ContainingNamespace; !scope.IsGlobalNamespace; scope = scope.ContainingNamespace)
        {
            var parent = scope.ToDisplayString();
            available.Add(parent);
        }

        foreach (var name in method.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            // An inferred type does not need its namespace imported for the word var
            if (name is IdentifierNameSyntax { IsVar: true })
            {
                continue;
            }

            var symbol = source.GetSymbolInfo(name).Symbol;
            if (symbol == null)
            {
                continue;
            }

            if (SymbolEqualityComparer.Default.Equals(symbol.ContainingType, selected.ContainingType))
            {
                if (symbol.DeclaredAccessibility == Accessibility.Private)
                {
                    return $"Move or expose the private dependency '{name}' first.";
                }

                if (!symbol.IsStatic && symbol is IFieldSymbol or IMethodSymbol or IPropertySymbol or IEventSymbol)
                {
                    return $"Remove the instance dependency '{name}' before moving.";
                }
            }

            if (name is IdentifierNameSyntax identifier && source.GetAliasInfo(identifier) != null)
            {
                return $"Replace the alias '{name}' with an explicit type before moving.";
            }

            var needed = symbol switch
            {
                INamedTypeSymbol { ContainingType: null } type when !IsQualified(name) => type.ContainingNamespace,
                IMethodSymbol { ReducedFrom: { } extension } => extension.ContainingNamespace,
                _ => null,
            };
            if (needed is { IsGlobalNamespace: false })
            {
                var import = needed.ToDisplayString();
                imports.Add(import);
            }
        }

        imports.ExceptWith(available);
        return string.Empty;
    }

    private static bool IsQualified(SimpleNameSyntax name)
    {
        return name.Parent is QualifiedNameSyntax qualified && qualified.Right == name
            || name.Parent is MemberAccessExpressionSyntax access && access.Name == name
            || name.Parent is AliasQualifiedNameSyntax;
    }

    private string AddImports(string insertion, SortedSet<string> imports)
    {
        if (imports.Count == 0)
        {
            return insertion;
        }

        var root = target.SyntaxTree.GetCompilationUnitRoot();
        var position = root.Usings.LastOrDefault()?.FullSpan.End ?? 0;
        var newline = FileContent.GetLineBreak(insertion);
        var prefix = position > 0 && !insertion.AsSpan(0, position).EndsWith(newline) ? newline : string.Empty;
        var directives = imports.Select(item => $"using {item};{newline}");
        return insertion.Insert(position, prefix + string.Concat(directives));
    }

    private string UpdateCalls(IMethodSymbol selected, INamedTypeSymbol owner, SourceChanges changes)
    {
        foreach (var tree in original.Compilation.SyntaxTrees)
        {
            var model = original.GetSemanticModel(tree);
            foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (name.Identifier.ValueText != selected.Name)
                {
                    continue;
                }

                var info = model.GetSymbolInfo(name);
                var access = name.Parent as MemberAccessExpressionSyntax;
                ExpressionSyntax expression = access?.Name == name ? access : name;
                var call = expression.Parent as InvocationExpressionSyntax;
                if (info.Symbol == null || info.CandidateReason == CandidateReason.LateBound
                    || call != null && model.GetOperation(call) is IDynamicInvocationOperation)
                {
                    return $"Resolve the ambiguous or dynamic use of '{name}' in '{tree.FilePath}' first.";
                }

                if (!SymbolEqualityComparer.Default.Equals(info.Symbol, selected))
                {
                    continue;
                }

                if (call?.Expression != expression || tree == target.SyntaxTree
                    || tree == method.SyntaxTree && method.Span.Contains(name.Span))
                {
                    return $"Use direct, nonrecursive calls to '{name}' outside the destination file. Review '{tree.FilePath}'.";
                }

                var visible = model.LookupSymbols(name.SpanStart, name: owner.Name);
                var qualifier = visible is [var only] && SymbolEqualityComparer.Default.Equals(only, owner)
                    ? target.Identifier.Text : owner.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                if (expression is MemberAccessExpressionSyntax member)
                {
                    if (member.Expression.DescendantTrivia().Any(trivia => SourceComments.IsComment(trivia)))
                    {
                        return $"Keep comments outside the caller qualifier in '{tree.FilePath}'.";
                    }

                    changes.Add(tree, member.Expression.Span, qualifier);
                }
                else
                {
                    changes.Insert(tree, name.SpanStart, qualifier + ".");
                }
            }
        }

        return string.Empty;
    }

    // Compilation alone cannot catch an import that silently selects another overload
    private string VerifyBindings(RefactorProject project, IMethodSymbol selected)
    {
        var tree = project.Find(target.SyntaxTree.FilePath);
        var moved = tree?.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .SingleOrDefault(item => item.Identifier.ValueText == selected.Name && item.Parent is ClassDeclarationSyntax type
                && type.Identifier.ValueText == target.Identifier.ValueText && type.Parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax);
        if (tree == null || moved == null)
        {
            return "Cannot verify the moved declaration.";
        }

        var after = project.Snapshot.GetSemanticModel(tree);
        var before = original.GetSemanticModel(method.SyntaxTree);
        if (after.GetDeclaredSymbol(moved) is not { } replacement
            || !Bindings(before, method).SequenceEqual(Bindings(after, moved)))
        {
            return "The moved method would bind to different dependencies. Qualify the affected names first.";
        }

        foreach (var file in original.Compilation.SyntaxTrees.Where(file => file.FilePath.Length > 0))
        {
            var updated = project.Find(file.FilePath);
            if (updated == null)
            {
                return $"Cannot verify callers in '{file.FilePath}'.";
            }

            var oldModel = original.GetSemanticModel(file);
            var newModel = project.Snapshot.GetSemanticModel(updated);
            var checkAll = file == target.SyntaxTree;
            var oldNames = Bindings(oldModel, file.GetRoot(), method, selected, checkAll);
            var newNames = Bindings(newModel, updated.GetRoot(), moved, replacement, checkAll);
            if (!oldNames.SequenceEqual(newNames))
            {
                return $"Moving '{selected.Name}' would change another binding in '{file.FilePath}'.";
            }
        }

        return string.Empty;
    }

    private static IEnumerable<string> Bindings(
        SemanticModel model,
        SyntaxNode root,
        MethodDeclarationSyntax? skip = null,
        IMethodSymbol? selected = null,
        bool checkAll = true)
    {
        foreach (var name in root.DescendantNodes(node => node != skip && node is not UsingDirectiveSyntax).OfType<SimpleNameSyntax>())
        {
            if (!checkAll && name.Identifier.ValueText != selected?.Name || name.Parent is UsingDirectiveSyntax)
            {
                continue;
            }

            var symbol = model.GetSymbolInfo(name).Symbol;
            if (symbol is IMethodSymbol { ReducedFrom: { } extension })
            {
                symbol = extension;
            }

            yield return symbol == null ? string.Empty
                : SymbolEqualityComparer.Default.Equals(symbol, selected) ? "<moved>"
                : symbol.GetDocumentationCommentId() ?? symbol.ToDisplayString();
        }
    }
}
