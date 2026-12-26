using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class RewriteTypeSourcesUseCase(TypeBindings bindings)
    : IUseCase<RewriteTypeSourcesRequest, Dictionary<MovementProject, List<RewrittenSource>>>
{
    public Result<Dictionary<MovementProject, List<RewrittenSource>>> Execute(RewriteTypeSourcesRequest request)
    {
        // Analyze each source against its original project in request order
        var projects = new Dictionary<MovementProject, List<RewrittenSource>>();
        var rewrite = new TypeReferenceRewrite(request.Move);

        foreach (var entry in request.Projects)
        {
            var rewritten = RewriteProject(entry.Key, entry.Value, rewrite);

            if (rewritten is not Result<List<RewrittenSource>>.Success { Value: var sources })
                return rewritten.PropagateFailure<Dictionary<MovementProject, List<RewrittenSource>>>();

            projects.Add(entry.Key, sources);
        }

        return new Result<Dictionary<MovementProject, List<RewrittenSource>>>.Success(projects);
    }

    private Result<List<RewrittenSource>> RewriteProject(
        MovementProject project,
        CSharpCompilation compilation,
        TypeReferenceRewrite rewrite)
    {
        var sources = new List<RewrittenSource>();

        foreach (var tree in project.Trees.Values)
        {
            var model = compilation.GetSemanticModel(tree);
            var expected = bindings.Read(model, rewrite.Move);
            var result = rewrite.Analyze(model);

            if (result is not Result<TypeReferences>.Success { Value: var references })
                return result.PropagateFailure<List<RewrittenSource>>();

            var source = Apply(tree, references, rewrite.Move, expected);
            sources.Add(source);
        }

        return new Result<List<RewrittenSource>>.Success(sources);
    }

    private RewrittenSource Apply(SyntaxTree tree, TypeReferences references, ResolveTypeMoveResult move, List<string> expected)
    {
        var moving = tree == move.Source;
        var path = moving ? move.Target : tree.FilePath;
        var text = tree
            .GetText()
            .WithChanges(references.Changes);
        var replacement = CSharpSyntaxTree.ParseText(text, path: path);
        var change = CreateChange(tree, replacement, moving);

        return new RewrittenSource
        {
            Tree = replacement,
            Change = change,
            ExpectedBindings = expected,
            UsesTarget = references.UsesTarget,
            Dependencies = references.Dependencies,
            Moving = moving
        };
    }

    private SourceChange? CreateChange(SyntaxTree tree, SyntaxTree replacement, bool moving)
    {
        var text = replacement.ToString();

        if (moving)
            return new SourceChange { Path = replacement.FilePath, EncodingSource = tree.FilePath, Text = text };

        var original = tree.ToString();

        if (original == text)
            return null;

        return new SourceChange { Path = tree.FilePath, Original = original, Text = text };
    }
}
