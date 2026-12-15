using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.MoveType;

internal class TypeMove(
    List<MoveProject> projects,
    MoveProject source,
    MoveProject destination,
    INamedTypeSymbol symbol,
    string target)
{
    public INamedTypeSymbol Symbol { get; } = symbol;
    public string OriginalNamespace { get; } = symbol.ContainingNamespace.ToDisplayString();
    public string NewNamespace { get; } = target;

    public string Plan(SyntaxTree declaration, PlannedSourceEdit move, List<PlannedSourceEdit> plans)
    {
        var documents = new List<MoveDocument>();
        foreach (var project in projects)
        {
            foreach (var tree in project.Compilation.SyntaxTrees.Where(item => item.FilePath.Length > 0))
            {
                var model = project.Compilation.GetSemanticModel(tree);
                var owner = tree == declaration ? destination : project;
                var document = new MoveDocument(model, owner, tree == declaration);
                var error = document.Analyze(this);
                if (error.Length > 0)
                {
                    return error;
                }

                documents.Add(document);
            }
        }

        foreach (var project in projects)
        {
            if (project.UsesMovedType && !project.NeedsSource)
            {
                project.References.Remove(source);
            }

            if (project.PlanReferences(projects) is { } plan)
            {
                plans.Add(plan);
            }
        }

        foreach (var document in documents)
        {
            var error = document.Rewrite(this, move, plans);
            if (error.Length > 0)
            {
                return error;
            }
        }

        var validation = MoveProject.Compile(projects);
        if (validation.Length > 0)
        {
            return validation;
        }

        var mappings = documents.ToDictionary(document => document.Original);
        foreach (var document in documents)
        {
            var error = document.Verify(mappings);
            if (error.Length > 0)
            {
                return error;
            }
        }

        return string.Empty;
    }

    public void TrackDependency(MoveProject owner, ISymbol member, bool moving, bool moved)
    {
        var dependency = moved ? destination : projects.Find(project =>
            project.Compilation.AssemblyName == member.ContainingAssembly?.Name);
        if (dependency == null || dependency == owner)
        {
            return;
        }

        if (moved || moving)
        {
            owner.References.Add(dependency);
        }

        if (dependency == source)
        {
            owner.NeedsSource = true;
        }
    }

    public void Transfer(SyntaxTree before, SyntaxTree after)
    {
        source.Compilation = source.Compilation.RemoveSyntaxTrees(before);
        destination.Compilation = destination.Compilation.AddSyntaxTrees(after);
    }
}
