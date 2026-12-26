using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ResolveImplementationMethodUseCase(GenerationCompilation project)
    : IUseCase<ResolveImplementationMethodRequest, ResolveImplementationMethodResult>
{
    public Result<ResolveImplementationMethodResult> Execute(ResolveImplementationMethodRequest request)
    {
        CSharpCompilation compilation;
        List<InterfaceDeclarationSyntax>? contracts;
        List<ClassDeclarationSyntax>? targets;

        // Load one project snapshot for declaration lookup and semantic checks
        try
        {
            compilation = project.Load(service: false, web: false, implicitUsings: false);

            // Find the candidate interfaces by full source path
            contracts = Declarations<InterfaceDeclarationSyntax>(compilation, request.ContractPath);

            // Find the candidate classes in the requested implementation file
            targets = Declarations<ClassDeclarationSyntax>(compilation, request.TargetPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or BadImageFormatException or System.Xml.XmlException)
        {
            return new Result<ResolveImplementationMethodResult>.Failure(exception.Message);
        }

        var name = Path.GetFileNameWithoutExtension(request.TargetPath);

        // Require one simple interface and one concrete target class
        if (contracts is not [var contract] || !SimpleContract(contract)
            || targets is not [var target] || !ConcreteClass(target, name))
        {
            return new Result<ResolveImplementationMethodResult>.Failure(
                $"Expected a concrete nonpartial class named '{name}' implementing only the selected interface.");
        }

        // Bind the class to the actual interface symbol
        var contractModel = compilation.GetSemanticModel(contract.SyntaxTree);
        var targetModel = compilation.GetSemanticModel(target.SyntaxTree);
        var symbol = targetModel.GetDeclaredSymbol(target);
        var expected = contractModel.GetDeclaredSymbol(contract);

        if (symbol == null || expected == null || !symbol.Interfaces.Contains(expected, SymbolEqualityComparer.Default))
            return new Result<ResolveImplementationMethodResult>.Failure("Expected a class implementing only the selected interface.");

        // Select one overload before checking its signature
        var methods = contract.Members
            .OfType<MethodDeclarationSyntax>()
            .Where(method => Matches(method, request.Selector, contract.Identifier.ValueText))
            .ToList();

        if (methods is not [var method])
            return new Result<ResolveImplementationMethodResult>.Failure("Method is missing or ambiguous.");

        var methodSymbol = contractModel.GetDeclaredSymbol(method);

        // Confirm the target still needs a method with a supported signature
        if (methodSymbol == null || !SupportedMethod(method))
            return new Result<ResolveImplementationMethodResult>.Failure("Expected built-in types and ordinary parameters.");

        if (symbol.FindImplementationForInterfaceMember(methodSymbol) != null)
            return new Result<ResolveImplementationMethodResult>.Failure($"Class already implements {request.Selector}.");

        var result = new ResolveImplementationMethodResult { Compilation = compilation, Target = target, Method = method };

        return new Result<ResolveImplementationMethodResult>.Success(result);
    }

    private List<T>? Declarations<T>(CSharpCompilation compilation, string path) where T : TypeDeclarationSyntax
    {
        var fullPath = Path.GetFullPath(path);
        var tree = compilation.SyntaxTrees.FirstOrDefault(x => x.FilePath.Equals(fullPath, SourcePaths.Comparison));

        return tree
            ?.GetCompilationUnitRoot()
            .DescendantNodes()
            .OfType<T>()
            .ToList();
    }

    private bool SimpleContract(InterfaceDeclarationSyntax contract) =>
        contract.BaseList == null && contract.TypeParameterList == null;

    private bool ConcreteClass(ClassDeclarationSyntax target, string name)
    {
        var unsupportedModifier = target.Modifiers.Any(x =>
            x.Kind() is SyntaxKind.PartialKeyword or SyntaxKind.AbstractKeyword or SyntaxKind.StaticKeyword);

        return target.Identifier.ValueText == name && !unsupportedModifier
            && target.TypeParameterList == null && target.BaseList?.Types.Count == 1;
    }

    private bool Matches(MethodDeclarationSyntax method, string selector, string contract)
    {
        var name = method.Identifier.ValueText;
        var types = method.ParameterList.Parameters.Select(x => x.Type?.ToString());
        var signature = $"{name}({string.Join(",", types)})";
        var unqualified = selector == name || selector == signature;

        return unqualified || selector == $"{contract}.{name}" || selector == $"{contract}.{signature}";
    }

    private bool SupportedMethod(MethodDeclarationSyntax method)
    {
        var simpleSignature = method.TypeParameterList == null && method.ReturnType is PredefinedTypeSyntax;
        var abstractMember = method.Modifiers.Count == 0 && method.Body == null && method.ExpressionBody == null;

        if (!simpleSignature || !abstractMember)
            return false;

        return method.ParameterList.Parameters.All(parameter =>
            parameter.Type is PredefinedTypeSyntax && parameter.Modifiers.Count == 0 && parameter.Default == null);
    }
}
