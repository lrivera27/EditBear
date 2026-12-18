using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Propagate;

internal class ResolveMappingsUseCase
{
    public MappingSelection Execute(PropagateRequest request)
    {
        var root = request.MappingRoot;
        if (root == null)
        {
            return new MappingSelection { Request = request };
        }

        if (!Directory.Exists(root))
        {
            return new MappingSelection { Error = "Choose an existing C# project directory for --map-all." };
        }

        var load = RefactorProject.Load(root, request.References, SourceScope.Project);
        if (load.Project is not { } project)
        {
            return new MappingSelection { Error = load.Error };
        }

        if (project.Incomplete.Length > 0)
        {
            return new MappingSelection { Error = project.Incomplete };
        }

        // An unresolved signature could hide another mapping between these classes
        var declarations = project.Snapshot.Compilation.GetDeclarationDiagnostics();
        var error = declarations.FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
        if (error != null)
        {
            return new MappingSelection { Error = $"Resolve C# declarations before --map-all. {error}" };
        }

        var resolver = new SymbolResolver(project);
        var model = FindClass(resolver, request.Model);
        if (model == null)
        {
            return MissingClass(request.Model);
        }

        var dto = FindClass(resolver, request.Dto);
        if (dto == null)
        {
            return MissingClass(request.Dto);
        }

        if (SymbolEqualityComparer.Default.Equals(model, dto))
        {
            return new MappingSelection { Error = "Choose two different classes for --map-all." };
        }

        return SelectFiles(project, request, model, dto);
    }

    private static INamedTypeSymbol? FindClass(SymbolResolver resolver, string name)
    {
        var selector = new MethodSelector(name);
        var lookup = resolver.Select(selector);
        if (lookup.Resolution?.Target is not INamedTypeSymbol { TypeKind: TypeKind.Class } type
            || type.DeclaringSyntaxReferences is not [var declaration]
            || declaration.GetSyntax() is not ClassDeclarationSyntax source || source.Identifier.Text != type.Name)
        {
            return null;
        }

        return type;
    }

    private static MappingSelection MissingClass(string name)
    {
        return new MappingSelection { Error = $"Choose one C# class for '{name}'. Use its namespace if needed." };
    }

    private static MappingSelection SelectFiles(
        RefactorProject project,
        PropagateRequest request,
        INamedTypeSymbol model,
        INamedTypeSymbol dto)
    {
        var snapshot = project.Snapshot;
        var matches = snapshot.Compilation.AnalyzeFiles(tree => FindMappings(snapshot, tree, model, dto));
        var files = new List<string>();
        foreach (var methods in matches)
        {
            if (methods.Count == 0)
            {
                continue;
            }

            // A file may contain both supported and unsupported mappings. Never skip a bound method
            foreach (var method in methods)
            {
                if (method.ReturnType is not IdentifierNameSyntax result
                    || method.ParameterList.Parameters is not [{ Type: IdentifierNameSyntax input }]
                    || !MatchesNames(result, input, model, dto))
                {
                    return new MappingSelection { Error = $"Review '{method.Identifier}' in '{method.SyntaxTree.FilePath}'. Use one input and simple type names." };
                }
            }

            files.Add(methods[0].SyntaxTree.FilePath);
        }

        if (files.Count == 0)
        {
            return new MappingSelection { Error = $"No mapping methods found between '{model}' and '{dto}'." };
        }

        var resolved = new PropagateRequest
        {
            Model = model.DeclaringSyntaxReferences[0].SyntaxTree.FilePath,
            Dto = dto.DeclaringSyntaxReferences[0].SyntaxTree.FilePath,
            Mappings = files,
            Properties = request.Properties,
            Transforms = request.Transforms,
            References = request.References,
            CheckProject = true,
            Preview = request.Preview,
        };
        return new MappingSelection { Request = resolved, Project = project };
    }

    private static bool MatchesNames(
        IdentifierNameSyntax result,
        IdentifierNameSyntax input,
        INamedTypeSymbol model,
        INamedTypeSymbol dto)
    {
        var from = input.Identifier.Text;
        var to = result.Identifier.Text;
        return from == model.Name && to == dto.Name || from == dto.Name && to == model.Name;
    }

    private static List<MethodDeclarationSyntax> FindMappings(
        CompilationSnapshot snapshot,
        SyntaxTree tree,
        INamedTypeSymbol model,
        INamedTypeSymbol dto)
    {
        var result = new List<MethodDeclarationSyntax>();
        var comparer = SymbolEqualityComparer.Default;
        var semantic = snapshot.GetSemanticModel(tree);
        foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            if (semantic.GetDeclaredSymbol(method) is not { } symbol)
            {
                continue;
            }

            var target = symbol.ReturnType;
            var forward = comparer.Equals(target, dto);
            if (!forward && !comparer.Equals(target, model))
            {
                continue;
            }

            var input = forward ? model : dto;
            if (symbol.Parameters.Any(parameter => comparer.Equals(parameter.Type, input)))
            {
                result.Add(method);
            }
        }

        return result;
    }
}
