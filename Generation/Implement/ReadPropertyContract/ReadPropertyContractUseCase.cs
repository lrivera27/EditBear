using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ReadPropertyContractUseCase(SourceWriter writer, GenerationRules rules)
    : IUseCase<ReadPropertyContractRequest, ReadPropertyContractResult>
{
    public Result<ReadPropertyContractResult> Execute(ReadPropertyContractRequest request)
    {
        // Retain the original interface text for the post-write check
        string source;

        try
        {
            source = writer.Read(request.Path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<ReadPropertyContractResult>.Failure(exception.Message);
        }

        // Parse the C# interface source
        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetCompilationUnitRoot();
        var invalidSyntax = root.ContainsDiagnostics || root.ContainsDirectives;

        // Require one simple public interface in a namespace
        if (invalidSyntax || root.Members is not [BaseNamespaceDeclarationSyntax scope]
            || scope.Members is not [InterfaceDeclarationSyntax contract] || !SupportedContract(contract))
        {
            return new Result<ReadPropertyContractResult>.Failure(
                "Expected one public interface in a namespace with simple properties.");
        }

        // Check names case-insensitively across both target languages
        var properties = ReadProperties(contract);

        if (properties == null)
            return new Result<ReadPropertyContractResult>.Failure("Expected unique built-in properties with get or get and set.");

        var result = new ReadPropertyContractResult
        {
            Source = source,
            Namespace = scope.Name.ToString(),
            Name = contract.Identifier.ValueText,
            Properties = properties
        };

        return new Result<ReadPropertyContractResult>.Success(result);
    }

    private bool SupportedContract(InterfaceDeclarationSyntax contract)
    {
        var isPublic = contract.Modifiers is [var visibility] && visibility.IsKind(SyntaxKind.PublicKeyword);
        var isSimple = contract.TypeParameterList == null && contract.BaseList == null;

        return isPublic && isSimple && contract.Members.Count > 0;
    }

    private List<ContractProperty>? ReadProperties(InterfaceDeclarationSyntax contract)
    {
        var properties = new List<ContractProperty>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { contract.Identifier.ValueText };

        foreach (var member in contract.Members)
        {
            var property = ReadProperty(member);

            if (property == null || !names.Add(property.Name))
                return null;

            properties.Add(property);
        }

        return properties;
    }

    private ContractProperty? ReadProperty(MemberDeclarationSyntax member)
    {
        if (member is not PropertyDeclarationSyntax { Type: PredefinedTypeSyntax type, AccessorList: { } list } property)
            return null;

        var ordinaryProperty = property.Modifiers.Count == 0 && property.Initializer == null && type.Keyword.Text != "void";

        if (!ordinaryProperty || !SupportedAccessors(list))
            return null;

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

    private bool SupportedAccessors(AccessorListSyntax list)
    {
        var ordinaryAccessors = list.Accessors.All(accessor =>
            accessor.Modifiers.Count == 0 && !accessor.SemicolonToken.IsMissing
            && accessor.Body == null && accessor.ExpressionBody == null);

        if (!ordinaryAccessors || list.Accessors.Count(x => x.IsKind(SyntaxKind.GetAccessorDeclaration)) != 1)
            return false;

        var getOrSet = list.Accessors.All(x =>
            x.IsKind(SyntaxKind.GetAccessorDeclaration) || x.IsKind(SyntaxKind.SetAccessorDeclaration));

        return getOrSet && list.Accessors.Count <= 2;
    }
}
