using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactor;

internal class ParameterObject(
    SymbolResolution resolution,
    ChangeSignatureRequest request,
    SourceChanges changes)
{
    public SignaturePlan Plan(RefactorProject project, IMethodSymbol target)
    {
        var plan = new SignaturePlan();
        if (resolution.Declarations.Keys.ToList() is not [{ Parent: MethodDeclarationSyntax method }]
            || target.IsExtensionMethod || target.IsGenericMethod || target.IsVirtual || target.IsOverride
            || target.IsAbstract || target.IsVararg || target.ContainingType.ContainingType != null
            || target.ContainingType.IsGenericType || target.ContainingType.IsFileLocal
            || target.Parameters.Length - request.ArgumentIndex < 2
            || target.Parameters.Take(request.ArgumentIndex).Any(parameter => parameter.IsOptional)
            || method.ContainsDirectives || method.ParameterList.DescendantTrivia().Any(SourceComments.IsComment)
            || method.GetLeadingTrivia().Any(item => item.HasStructure && SourceComments.IsComment(item)))
        {
            plan.Error = "Group at least two trailing parameters of one concrete method. Review optional prefixes, comments, directives and contracts.";
            return plan;
        }

        var type = request.Parameter;
        var variable = request.AddedParameterName;
        if (type == variable || method.DescendantTokens().Any(token => token.ValueText == variable)
            || target.ContainingNamespace.GetMembers(type).Any())
        {
            plan.Error = "Choose an unused options class and parameter name.";
            return plan;
        }

        var properties = new Dictionary<int, string>();
        var declarations = new List<string>();
        plan.Error = PlanProperties(method, properties, declarations);
        if (plan.Error.Length > 0)
        {
            return plan;
        }

        plan.Error = ChangeDeclaration(method, target, properties);
        if (plan.Error.Length > 0)
        {
            return plan;
        }

        plan.Declarations = 1;
        var calls = new ParameterObjectCalls(request, properties, changes);
        plan.Error = calls.Apply(resolution, plan);
        if (plan.Error.Length == 0)
        {
            plan.Error = Generate(project, target, method, declarations);
        }

        return plan;
    }

    private string PlanProperties(
        MethodDeclarationSyntax method,
        Dictionary<int, string> properties,
        List<string> declarations)
    {
        var parameters = method.ParameterList.Parameters;
        for (var index = request.ArgumentIndex; index < parameters.Count; index++)
        {
            var parameter = parameters[index];
            var type = parameter.Type;
            var simple = type is NullableTypeSyntax nullable ? nullable.ElementType : type;
            if (simple is not PredefinedTypeSyntax || parameter.Modifiers.Count > 0 || parameter.AttributeLists.Count > 0
                || parameter.Default is { Value: not LiteralExpressionSyntax })
            {
                return "Group ordinary built-in value or string parameters with literal defaults only.";
            }

            var name = parameter.Identifier.ValueText;
            var property = char.ToUpperInvariant(name[0]) + name[1..];
            if (property == request.Parameter || properties.ContainsValue(property))
            {
                return $"Choose distinct property names. Review '{property}'.";
            }

            properties.Add(index, property);
            var initial = parameter.Default == null ? string.Empty : $" = {parameter.Default.Value};";
            var required = type is PredefinedTypeSyntax primitive && primitive.Keyword.IsKind(SyntaxKind.StringKeyword)
                && parameter.Default == null ? "required " : string.Empty;
            declarations.Add($"    public {required}{type} {property} {{ get; set; }}{initial}");
        }

        return string.Empty;
    }

    private string ChangeDeclaration(
        MethodDeclarationSyntax method,
        IMethodSymbol target,
        Dictionary<int, string> properties)
    {
        var tree = method.SyntaxTree;
        var model = resolution.Snapshot.GetSemanticModel(tree);
        var flow = method.Body != null ? model.AnalyzeDataFlow(method.Body)
            : method.ExpressionBody != null ? model.AnalyzeDataFlow(method.ExpressionBody.Expression) : null;
        if (flow == null || !flow.Succeeded)
        {
            return "Choose a method with an analyzable body.";
        }

        foreach (var parameter in target.Parameters.Skip(request.ArgumentIndex))
        {
            if (flow.WrittenInside.Contains(parameter, SymbolEqualityComparer.Default)
                || flow.CapturedInside.Contains(parameter, SymbolEqualityComparer.Default))
            {
                return $"Review assignments or captures of '{parameter.Name}' before grouping.";
            }
        }

        var parameters = method.ParameterList.Parameters;
        var span = TextSpan.FromBounds(parameters[request.ArgumentIndex].SpanStart, parameters[^1].Span.End);
        changes.Add(tree, span, $"{request.Parameter} {request.AddedParameterName}");
        foreach (var name in method.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (model.GetSymbolInfo(name).Symbol is not IParameterSymbol parameter
                || !SymbolEqualityComparer.Default.Equals(parameter.ContainingSymbol, target)
                || !properties.TryGetValue(parameter.Ordinal, out var property))
            {
                continue;
            }

            if (name.Parent is AnonymousObjectMemberDeclaratorSyntax or NameColonSyntax
                || name.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax }
                || name.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression.ToString() == "nameof"))
            {
                return $"Review name-sensitive uses of '{parameter.Name}' before grouping.";
            }

            changes.Replace(name.Identifier, $"{request.AddedParameterName}.{property}");
        }

        return string.Empty;
    }

    private string Generate(
        RefactorProject project,
        IMethodSymbol target,
        MethodDeclarationSyntax method,
        List<string> declarations)
    {
        var owner = method.SyntaxTree.FilePath;
        var directory = Path.GetDirectoryName(owner);
        if (directory == null)
        {
            return "Choose a method in a source file.";
        }

        var source = method.SyntaxTree.GetText().ToString();
        var newline = FileContent.GetLineBreak(source);
        var scope = target.ContainingNamespace;
        var header = scope.IsGlobalNamespace ? string.Empty : $"namespace {scope};{newline}{newline}";
        var visible = target.ContainingType.DeclaredAccessibility == Accessibility.Public
            && target.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal;
        var access = visible ? "public" : "internal";
        var members = string.Join(newline, declarations);
        var content = $"{header}{access} class {request.Parameter}{newline}{{{newline}{members}{newline}}}{newline}";
        var destination = Path.Combine(directory, request.Parameter + ".cs");
        return project.Generate(owner, destination, content);
    }
}
