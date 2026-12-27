using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Profiling;

[Generator]
public class WorkflowGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var calls = context.SyntaxProvider
            .CreateSyntaxProvider(IsCandidate, Intercept)
            .Where(source => source != null)
            .Collect();

        context.RegisterSourceOutput(calls, WriteInterceptors);
    }

    private bool IsCandidate(SyntaxNode node, CancellationToken cancellation)
    {
        return node is InvocationExpressionSyntax
        {
            Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Run" or "Execute" or "Orchestrate" }
        };
    }

    private string? Intercept(GeneratorSyntaxContext context, CancellationToken cancellation)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        var model = context.SemanticModel;
        var info = model.GetSymbolInfo(call, cancellation);

        if (info.Symbol is not IMethodSymbol { ReceiverType: { } receiver } method)
            return null;

        var route = Route(method);

        if (route == null)
            return null;

        var location = model.GetInterceptableLocation(call, cancellation);

        if (location == null)
            return null;

        var attribute = location.GetInterceptsLocationAttributeSyntax();
        var target = receiver.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var result = method.ReturnType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var inputs = method.Parameters.Select(parameter => $"{TypeName(parameter)} {parameter.Name}");
        var parameters = string.Join(", ", inputs);
        var names = method.Parameters.Select(parameter => parameter.Name);
        var arguments = string.Join(", ", names);
        var skipped = Skipped(method);

        return $$"""
            {{attribute}}
            public static {{result}} Step_INDEX_(this {{target}} target, {{parameters}})
            {
                using var trace = WorkflowTrace.Start(target, "{{route}}", {{skipped}});
                var outcome = target.{{method.Name}}({{arguments}});
                trace?.Complete(outcome);
                return outcome;
            }
        """;
    }

    private string? Route(IMethodSymbol method)
    {
        if (method.Name == "Run")
            return method.ContainingType.Name.EndsWith("Command", StringComparison.Ordinal) ? "command" : null;

        if (method.ReturnType is not INamedTypeSymbol { Name: "Result", Arity: 1 })
            return null;

        // Measure the caller once. Bind and the join extensions forward to an interface internally
        if (method.ContainingType.TypeKind == TypeKind.Interface)
            return null;

        if (method.ReducedFrom == null)
            return "direct";

        if (method.Name == "Orchestrate")
            return "result";

        return method.Parameters.Length == 1 ? "bind" : "combined";
    }

    private string TypeName(IParameterSymbol parameter)
    {
        return parameter.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    private string Skipped(IMethodSymbol method)
    {
        var failures = method.Parameters
            .Where(parameter => parameter.Type is INamedTypeSymbol { Name: "Result", Arity: 1 })
            .Select(parameter => $"{parameter.Name} is {TypeName(parameter)}.Failure")
            .ToList();

        return failures.Count == 0 ? "false" : string.Join(" || ", failures);
    }

    private void WriteInterceptors(SourceProductionContext context, ImmutableArray<string?> calls)
    {
        var source = new StringBuilder("""
            namespace EditBear.Profiling;

            [global::System.Diagnostics.DebuggerStepThrough]
            internal static class WorkflowInterceptors
            {
            """);
        var index = 0;

        foreach (var call in calls.OfType<string>())
        {
            var number = index.ToString();
            var interceptor = call.Replace("_INDEX_", number);
            source.AppendLine();
            source.AppendLine(interceptor);
            index++;
        }

        source.AppendLine("}");
        context.AddSource("WorkflowInterceptors.g.cs", source.ToString());
    }
}
