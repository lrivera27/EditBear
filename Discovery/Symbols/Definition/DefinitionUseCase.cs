using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.Discovery.Symbols;

public class DefinitionUseCase : IUseCase<CompileScopeResult, LookupResult>
{
    public Result<LookupResult> Execute(CompileScopeResult scope)
    {
        var request = scope.Request;
        var binding = new SymbolBinding();
        var failure = scope.ReadFailure ?? scope.Library.Concat(scope.Sources)
            .Select(binding.CheckSource).FirstOrDefault(message => message != null);
        if (failure != null)
        {
            return new Result<LookupResult>.Failure($"Search incomplete. {failure}");
        }

        var file = Path.GetRelativePath(Environment.CurrentDirectory, request.Path);
        var tree = scope.Sources.FirstOrDefault(source => source.FilePath.Equals(file, StringComparison.OrdinalIgnoreCase));
        if (tree == null)
        {
            return new Result<LookupResult>.Failure($"'{request.Path}' is outside the scan. Run definition from the C# source root.");
        }

        var lines = tree.GetText().Lines;
        if (request.Line > lines.Count || request.Column > lines[request.Line - 1].Span.Length)
        {
            return new Result<LookupResult>.Failure("Position outside source.");
        }

        var position = lines[request.Line - 1].Start + request.Column - 1;
        var token = tree.GetRoot().FindToken(position);
        if (!token.Span.Contains(position) || token.Parent is not (SimpleNameSyntax or PredefinedTypeSyntax))
        {
            return new Result<LookupResult>.Failure("Point inside a type or method identifier at a use site.");
        }

        var model = scope.Compilation.GetSemanticModel(tree);
        var call = token.Parent is SimpleNameSyntax name ? binding.Invocation(name) : null;
        if (call != null && model.GetOperation(call) is IDynamicInvocationOperation)
        {
            return new Result<LookupResult>.Failure("Call resolved at runtime.");
        }

        var symbol = model.GetSymbolInfo(call ?? token.Parent).Symbol;
        if (symbol is not (IMethodSymbol or INamedTypeSymbol))
        {
            return new Result<LookupResult>.Failure("Cannot resolve identifier. For external types use --reference Library.dll.");
        }

        var target = binding.Normalize(symbol);
        var location = target.Locations.FirstOrDefault(loc => loc.IsInSource);
        if (request.Project != null && !scope.Library.Any(source => source == location?.SourceTree))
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
