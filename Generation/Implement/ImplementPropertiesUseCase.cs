using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ImplementPropertiesUseCase(SourceWriter writer, GenerationRules rules, ImplementationBuilder builder)
{
    public Result<GenerationPlan> Execute(List<string> args)
    {
        var plan = new GenerationPlan();

        try
        {
            var error = Plan(args, plan);

            return Result<GenerationPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<GenerationPlan>.Failure(exception.Message);
        }
    }

    private string? Plan(List<string> args, GenerationPlan plan)
    {
        var constructor = args.LastOrDefault() == "--constructor";
        var outputs = constructor ? args.Skip(1).SkipLast(1).ToList() : args.Skip(1).ToList();
        if (outputs.Count == 0 || !args[0].EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            return "Usage: implement Interface.cs Output.cs [Output.vb] [--constructor] --preview|--apply|--verify";
        }

        var source = writer.Read(args[0]);
        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetCompilationUnitRoot();
        if (root.ContainsDiagnostics || root.ContainsDirectives
            || root.Members is not [BaseNamespaceDeclarationSyntax scope]
            || scope.Members is not [InterfaceDeclarationSyntax contract]
            || contract.Modifiers is not [var visibility] || !visibility.IsKind(SyntaxKind.PublicKeyword)
            || contract.TypeParameterList != null || contract.BaseList != null || contract.Members.Count == 0)
        {
            return "Expected one public interface in a namespace with simple properties.";
        }

        var properties = new List<ContractProperty>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { contract.Identifier.ValueText };
        foreach (var member in contract.Members)
        {
            var property = ReadProperty(member);
            if (property == null || !names.Add(property.Name))
            {
                return "Expected unique built-in properties with get or get and set.";
            }

            properties.Add(property);
            constructor |= !property.Writable;
        }

        var namespaceName = scope.Name.ToString();
        var interfaceName = contract.Identifier.ValueText;
        foreach (var path in outputs)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (!rules.ClassName(name) || !names.Add(name) || extension is not (".cs" or ".vb") || path.StartsWith("--"))
            {
                return $"Invalid implementation destination: {path}";
            }

            var text = builder.Build(namespaceName, interfaceName, name, properties, constructor, extension == ".vb");
            plan.Changes.Add(new SourceChange { Path = path, Text = text });
        }

        var count = properties.Count * outputs.Count;
        var assignments = constructor ? count : 0;
        plan.Report = $"Exact match for {outputs.Count} files, {count} properties, {assignments} constructor assignments. Build and tests not run.";
        var classes = outputs.Count == 1 ? "class" : "classes";
        var members = count == 1 ? "property" : "properties";
        plan.Action = $"created {outputs.Count} {classes} with {count} {members}";
        plan.ContractPath = args[0];
        plan.OriginalContract = source;
        return null;
    }

    private ContractProperty? ReadProperty(MemberDeclarationSyntax member)
    {
        if (member is not PropertyDeclarationSyntax { Type: PredefinedTypeSyntax type, AccessorList: { } list } property
            || property.Modifiers.Count != 0 || property.Initializer != null || type.Keyword.Text == "void"
            || list.Accessors.Any(x => x.Modifiers.Count != 0 || x.SemicolonToken.IsMissing || x.Body != null || x.ExpressionBody != null)
            || list.Accessors.Count(x => x.IsKind(SyntaxKind.GetAccessorDeclaration)) != 1
            || list.Accessors.Any(x => !x.IsKind(SyntaxKind.GetAccessorDeclaration) && !x.IsKind(SyntaxKind.SetAccessorDeclaration))
            || list.Accessors.Count > 2)
        {
            return null;
        }

        var name = property.Identifier.ValueText;
        var parameter = rules.ParameterName(name);
        return new ContractProperty
        {
            Name = name,
            Parameter = parameter,
            Type = type.Keyword.Text,
            Writable = list.Accessors.Count == 2
        };
    }
}
