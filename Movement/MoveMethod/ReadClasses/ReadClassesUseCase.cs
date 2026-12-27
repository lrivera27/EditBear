using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class ReadClassesUseCase(MovementPaths paths, MovementSources sources) : IUseCase<ReadClassesRequest, ReadClassesResult>
{
    public Result<ReadClassesResult> Execute(ReadClassesRequest request)
    {
        try
        {
            // Check both paths before decoding either source
            var invalid = paths.Validate(request.Source) ?? paths.Validate(request.Destination);

            if (invalid != null)
                return new Result<ReadClassesResult>.Failure(invalid);

            // Keep both syntax trees for the entire move
            var sourcePath = Path.GetFullPath(request.Source);
            var source = sources.Read(sourcePath);
            var destinationPath = Path.GetFullPath(request.Destination);
            var destination = sources.Read(destinationPath);

            if (SourcePaths.Comparer.Equals(source.FilePath, destination.FilePath))
                return new Result<ReadClassesResult>.Failure("Choose different files.");

            // Require a single unambiguous class in each file
            var origin = Owner(source);
            var target = Owner(destination);

            if (origin == null || target == null)
            {
                return new Result<ReadClassesResult>.Failure(
                    "Choose one nonpartial class per file without directives or syntax errors.");
            }

            var result = new ReadClassesResult { Source = origin, Destination = target };

            return new Result<ReadClassesResult>.Success(result);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new Result<ReadClassesResult>.Failure(exception.Message);
        }
    }

    private ClassDeclarationSyntax? Owner(SyntaxTree tree)
    {
        var root = tree.GetRoot();

        if (root.ContainsDiagnostics || root.ContainsDirectives)
            return null;

        var classes = root
            .DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .Where(item => item.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax)
            .ToList();

        if (classes is not [var owner])
            return null;

        return owner.Modifiers.Any(SyntaxKind.PartialKeyword) ? null : owner;
    }
}
