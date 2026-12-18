using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactor;

internal class SharedDependencyUseCase
{
    public SignaturePlan Execute(RefactorProject project, SharedDependencyRequest request)
    {
        if (request.Create)
        {
            var error = CreateDependency(project, request);
            if (error.Length > 0)
            {
                return new SignaturePlan { Error = error };
            }
        }

        var resolver = new SymbolResolver(project);
        var lookup = resolver.Resolve(request.Dependency);
        if (lookup.Resolution?.Target is not INamedTypeSymbol
            { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false, IsFileLocal: false, ContainingType: null } dependency
            || !dependency.InstanceConstructors.Any(constructor => constructor.Parameters.Length == 0))
        {
            return new SignaturePlan { Error = "Choose one concrete source dependency with a parameterless constructor. To create a new class use --shared Name --create." };
        }

        var name = CSharpMembers.DependencyParameter(dependency.Name);
        if (!SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
        {
            return new SignaturePlan { Error = $"Cannot derive a parameter name from '{dependency.Name}'." };
        }

        var changes = new SourceChanges();
        var targets = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        var writtenType = dependency.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        foreach (var selector in request.Targets)
        {
            var target = resolver.Resolve(selector);
            if (target.Resolution is not { } resolution)
            {
                return new SignaturePlan { Error = target.Error };
            }

            if (resolution.Incomplete.Length > 0 || resolution.RenameRestriction.Length > 0)
            {
                return new SignaturePlan { Error = resolution.Incomplete + resolution.RenameRestriction };
            }

            if (resolution.Target is not INamedTypeSymbol type || !targets.Add(type)
                || type.DeclaringSyntaxReferences is not [var syntax]
                || syntax.GetSyntax() is not ClassDeclarationSyntax { ParameterList: { } parameters } declaration
                || !CanAdd(type, dependency, declaration, name))
            {
                return new SignaturePlan { Error = $"Choose a distinct class with a simple primary constructor and no '{name}' member. Review '{selector}'." };
            }

            Append(changes, parameters, $"{writtenType} {name}");
        }

        var plan = new SignaturePlan { Declarations = targets.Count };
        var calls = new SharedDependencyCalls(writtenType, name, changes);
        plan.Error = calls.Apply(project.Snapshot, targets, plan);
        if (plan.Error.Length > 0)
        {
            return plan;
        }

        var original = project.Snapshot;
        plan.Error = project.Change(changes);
        if (plan.Error.Length == 0 && request.ShowContext)
        {
            var context = new SharedDependencyContext(original, targets, calls);
            var generated = request.Create ? dependency : null;
            var createFixture = request.FixtureName.Length > 0;
            var usage = request.TestInputs.Count > 0 ? new SharedDependencyTestUsage(request.TestInputs, createFixture) : null;
            plan.Context = context.Describe(project, name, generated, usage);
            if (createFixture)
            {
                plan.Error = SharedDependencyFixture.Create(project, request, usage?.Launcher, plan.Context);
            }
        }

        return plan;
    }

    private static string CreateDependency(RefactorProject project, SharedDependencyRequest request)
    {
        var name = request.Dependency;
        var compilation = project.Snapshot.Compilation;
        if (!SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None
            || compilation.GetSymbolsWithName(name, SymbolFilter.Type).Any())
        {
            return "Use --create with an unused, unqualified class name. Omit --create to wire an existing dependency.";
        }

        var resolver = new SymbolResolver(project);
        var first = resolver.Resolve(request.Targets[0]);
        if (first.Resolution?.Target is not INamedTypeSymbol { DeclaringSyntaxReferences: [var syntax] } type
            || syntax.GetSyntax() is not ClassDeclarationSyntax declaration)
        {
            return first.Error.Length > 0 ? first.Error : "Choose one source class as the first target.";
        }

        var owner = declaration.SyntaxTree.FilePath;
        var directory = Path.GetDirectoryName(owner);
        var scope = type.ContainingNamespace;
        if (directory == null || scope.GetMembers(name).Any())
        {
            return $"Choose an unused sibling class name. Review '{name}'.";
        }

        var original = declaration.SyntaxTree.GetText().ToString();
        var newline = FileContent.GetLineBreak(original);
        var header = scope.IsGlobalNamespace ? string.Empty : $"namespace {scope};{newline}{newline}";
        var source = $"{header}public class {name}{newline}{{{newline}}}{newline}";
        var destination = Path.Combine(directory, name + ".cs");
        return project.Generate(owner, destination, source);
    }

    private static bool CanAdd(
        INamedTypeSymbol type,
        INamedTypeSymbol dependency,
        ClassDeclarationSyntax declaration,
        string name)
    {
        if (type.TypeKind != TypeKind.Class || type.IsAbstract || type.IsGenericType || type.IsFileLocal
            || type.ContainingType != null || SymbolEqualityComparer.Default.Equals(type, dependency)
            || declaration.Modifiers.Any(SyntaxKind.PartialKeyword) || declaration.ContainsDirectives
            || type.InstanceConstructors is not [var constructor] || type.GetMembers(name).Length > 0
            || declaration.DescendantTokens().Any(token => token.ValueText == name)
            || declaration.GetLeadingTrivia().Any(item => item.HasStructure && SourceComments.IsComment(item)))
        {
            return false;
        }

        return constructor.Parameters.All(parameter => !parameter.IsOptional && !parameter.IsParams
            && !SymbolEqualityComparer.Default.Equals(parameter.Type, dependency));
    }

    private static void Append(SourceChanges changes, BaseParameterListSyntax list, string value)
    {
        var position = list.GetLastToken().GetPreviousToken().Span.End;
        var last = list.Parameters.LastOrDefault();
        var insertion = CSharpMembers.ParameterSuffix(last, value);
        changes.Insert(list.SyntaxTree, position, insertion);
    }
}
