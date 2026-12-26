using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.Discovery.Symbols;

public class DefinitionUseCase(SymbolBinding binding) : IUseCase<CompileScopeResult, LookupResult>
{
    public Result<LookupResult> Execute(CompileScopeResult scope)
    {
        // Check that all sources can be searched
        var failure = ValidateSources(scope);

        if (failure != null)
        {
            return new Result<LookupResult>.Failure($"Search incomplete. {failure}");
        }

        var request = scope.Request;

        // Find the requested file among the caller's sources
        var tree = FindSource(scope);

        if (tree == null)
        {
            return new Result<LookupResult>.Failure($"'{request.Path}' is outside the scan. Run definition from the C# source root.");
        }

        // Convert the line and column to a position in the file
        var position = FindPosition(tree, request);

        if (position == null)
        {
            return new Result<LookupResult>.Failure("Position outside source.");
        }

        // Find the type or method name at that position
        var identifier = FindIdentifier(tree, position.Value);

        if (identifier == null)
        {
            return new Result<LookupResult>.Failure("Point inside a type or method identifier at a use site.");
        }

        // Check whether the compiler can bind the call before runtime
        var model = scope.Compilation.GetSemanticModel(tree);
        var useSite = FindCompileTimeUseSite(model, identifier);

        if (useSite == null)
        {
            return new Result<LookupResult>.Failure("Call resolved at runtime.");
        }

        // Resolve the call or name to a method or type
        var symbol = ResolveMethodOrType(model, useSite);

        if (symbol == null)
        {
            return new Result<LookupResult>.Failure("Cannot resolve identifier. For external types use --reference Library.dll.");
        }

        // Follow the symbol back to its original definition
        var target = binding.Normalize(symbol);

        // Report the source location or identify a metadata definition
        return DescribeTarget(scope, target);
    }

    private string? ValidateSources(CompileScopeResult scope)
    {
        return scope.ReadFailure ?? scope.Library
            .Concat(scope.Sources)
            .Select(binding.CheckSource)
            .FirstOrDefault(message => message != null);
    }

    private SyntaxTree? FindSource(CompileScopeResult scope)
    {
        var file = Path.GetRelativePath(Environment.CurrentDirectory, scope.Request.Path);

        return scope.Sources.FirstOrDefault(source => source.FilePath.Equals(file, StringComparison.OrdinalIgnoreCase));
    }

    private int? FindPosition(SyntaxTree tree, LookupRequest request)
    {
        var lines = tree.GetText().Lines;

        if (request.Line < 1 || request.Line > lines.Count)
        {
            return null;
        }

        var line = lines[request.Line - 1];

        if (request.Column < 1 || request.Column > line.Span.Length)
        {
            return null;
        }

        return line.Start + request.Column - 1;
    }

    private SyntaxNode? FindIdentifier(SyntaxTree tree, int position)
    {
        var token = tree
            .GetRoot()
            .FindToken(position);

        if (!token.Span.Contains(position) || token.Parent is not (SimpleNameSyntax or PredefinedTypeSyntax))
        {
            return null;
        }

        return token.Parent;
    }

    private SyntaxNode? FindCompileTimeUseSite(SemanticModel model, SyntaxNode identifier)
    {
        var call = identifier is SimpleNameSyntax name ? binding.Invocation(name) : null;

        if (call != null && model.GetOperation(call) is IDynamicInvocationOperation)
        {
            return null;
        }

        return call ?? identifier;
    }

    private ISymbol? ResolveMethodOrType(SemanticModel model, SyntaxNode useSite)
    {
        var symbol = model.GetSymbolInfo(useSite).Symbol;

        return symbol is IMethodSymbol or INamedTypeSymbol ? symbol : null;
    }

    private Result<LookupResult> DescribeTarget(CompileScopeResult scope, ISymbol target)
    {
        var location = target.Locations.FirstOrDefault(loc => loc.IsInSource);

        if (scope.Request.Project != null && !scope.Library.Any(source => source == location?.SourceTree))
        {
            return new Result<LookupResult>.Failure("Expected a definition in the direct ProjectReference.");
        }

        if (location == null)
        {
            return Describe($"Metadata {target} (no source location)");
        }

        var span = location.GetLineSpan();
        var start = span.StartLinePosition;

        return Describe($"Definition {span.Path}:{start.Line + 1}:{start.Character + 1}  {target}");
    }

    private Result<LookupResult> Describe(string text)
    {
        var result = new LookupResult { Text = text };

        return new Result<LookupResult>.Success(result);
    }
}
