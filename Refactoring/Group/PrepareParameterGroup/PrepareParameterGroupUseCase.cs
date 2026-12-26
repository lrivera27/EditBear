using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class PrepareParameterGroupUseCase(MemberRelations relations) : IUseCase<MemberChangeRequest, ParameterGroup>
{
    private const string InvalidMethod = "Choose one ordinary method and a valid class and parameter name.";
    private const string InvalidRange = "Choose at least two simple parameters with no conflicts.";
    private const int MinimumGroupSize = 2;

    public Result<ParameterGroup> Execute(MemberChangeRequest request)
    {
        var project = request.Selection.Project;

        // Restrict grouping to one ordinary method with no related contracts
        if (request.Selection.Members is not [IMethodSymbol method] || !OrdinaryMethod(project, method))
            return new Result<ParameterGroup>.Failure(InvalidMethod);

        if (method.DeclaringSyntaxReferences
            .SingleOrDefault()
            ?.GetSyntax() is not MethodDeclarationSyntax declaration)
            return new Result<ParameterGroup>.Failure(InvalidMethod);

        // Validate the class and parameter names before resolving the parameter range
        var words = request.Options.Argument.Split(' ');

        if (words is not [var type, var name] || !project.Identifier(type) || !project.Identifier(name))
            return new Result<ParameterGroup>.Failure(InvalidMethod);

        if (project.PossibleVisualBasicUse(method.Name))
            return new Result<ParameterGroup>.Failure(InvalidMethod);

        // Group the chosen parameter and every parameter after it
        var first = FirstParameter(method, request.Options.Value);

        // Reject short ranges, conflicts and unsupported parameter forms
        if (!ValidRange(method, declaration, first, name))
            return new Result<ParameterGroup>.Failure(InvalidRange);

        // Generate properties from built-in types and preserve literal defaults
        var parameters = declaration.ParameterList.Parameters
            .Skip(first)
            .ToList();

        if (!parameters.All(SupportedProperty))
            return new Result<ParameterGroup>.Failure("Only built-in types and literal defaults are supported.");

        var properties = parameters
            .Select(PropertyName)
            .ToList();

        // Render the class in the method's namespace
        var lines = ClassLines(method, type, parameters, properties);

        // Check for a file collision beside the declaration
        var file = CreateClass(project, declaration, type, lines);

        if (file is not Result<SourceChange>.Success { Value: var created })
            return file.PropagateFailure<ParameterGroup>();

        var group = new ParameterGroup
        {
            Method = method,
            Declaration = declaration,
            First = first,
            Type = type,
            Name = name,
            Properties = properties,
            File = created
        };

        return new Result<ParameterGroup>.Success(group);
    }

    private bool OrdinaryMethod(RefactoringProject project, IMethodSymbol method)
    {
        if (method.ContainingType.TypeKind != TypeKind.Class || method.IsVirtual || method.IsOverride || method.IsExtensionMethod)
            return false;

        return relations.Family(project, method).Count == 1;
    }

    private int FirstParameter(IMethodSymbol method, string first)
    {
        if (int.TryParse(first, out var index))
            return index - 1;

        return method.Parameters.FirstOrDefault(p => p.Name == first)?.Ordinal ?? -1;
    }

    private bool ValidRange(IMethodSymbol method, MethodDeclarationSyntax declaration, int first, string name)
    {
        if (first < 0 || first > method.Parameters.Length - MinimumGroupSize)
            return false;

        if (method.Parameters.Any(p => p.RefKind != RefKind.None || p.IsParams))
            return false;

        if (declaration
            .DescendantTokens()
            .Any(t => t.ValueText == name))
            return false;

        return !declaration.ParameterList
            .ToString()
            .Contains('/');
    }

    private bool SupportedProperty(ParameterSyntax parameter)
    {
        var builtIn = parameter.Type is PredefinedTypeSyntax or NullableTypeSyntax { ElementType: PredefinedTypeSyntax };

        return builtIn && parameter.Default?.Value is null or LiteralExpressionSyntax;
    }

    private string PropertyName(ParameterSyntax parameter)
    {
        var name = parameter.Identifier.ValueText;

        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    private List<string> ClassLines(
        IMethodSymbol method,
        string type,
        List<ParameterSyntax> parameters,
        List<string> properties)
    {
        var ns = method.ContainingNamespace;
        var accessibility = method.ContainingType.DeclaredAccessibility == Accessibility.Public ? "public" : "internal";
        var lines = new List<string>();

        if (!ns.IsGlobalNamespace)
            lines.Add($"namespace {ns};");

        lines.Add($"{accessibility} class {type}");
        lines.Add("{");

        for (var index = 0; index < parameters.Count; index++)
        {
            var parameter = parameters[index];
            var initializer = parameter.Default == null ? "" : $" = {parameter.Default.Value};";
            lines.Add($"    public {parameter.Type} {properties[index]} {{ get; set; }}{initializer}");
        }

        lines.Add("}");

        return lines;
    }

    private Result<SourceChange> CreateClass(
        RefactoringProject project,
        MethodDeclarationSyntax declaration,
        string type,
        List<string> lines)
    {
        var source = declaration.SyntaxTree.FilePath;
        var directory = Path.GetDirectoryName(source) ?? project.Root;
        var destination = Path.Combine(directory, type + ".cs");
        var newline = project.Newline(declaration);
        var text = string.Join(newline, lines) + newline;

        return project.CreateFile(destination, text, source);
    }
}
