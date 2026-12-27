using EditBear.Writing;

namespace EditBear.Generation;

public class GeneratePropertyImplementationsUseCase(GenerationRules rules)
    : IUseCase<GeneratePropertyImplementationsRequest, GenerationPlan>
{
    public Result<GenerationPlan> Execute(GeneratePropertyImplementationsRequest request)
    {
        // Render the resolved classes in the requested output order
        var changes = new List<SourceChange>();

        foreach (var target in request.Targets)
        {
            var text = target.Language switch
            {
                ImplementationLanguage.CSharp => RenderCSharp(request.Contract, target.ClassName, request.IncludeConstructor),
                ImplementationLanguage.VisualBasic => RenderVisualBasic(request.Contract, target.ClassName, request.IncludeConstructor),
                _ => null
            };

            if (text == null)
                return new Result<GenerationPlan>.Failure($"Invalid implementation destination: {target.Path}");

            changes.Add(new SourceChange { Path = target.Path, Text = text });
        }

        // Count generated properties across all outputs and preserve the source snapshot
        var count = request.Contract.Properties.Count * changes.Count;
        var plan = new GenerationPlan
        {
            Changes = changes,
            PropertyCount = count,
            ConstructorAssignments = request.IncludeConstructor ? count : 0,
            ContractPath = request.Contract.Path,
            OriginalContract = request.Contract.Source
        };

        return new Result<GenerationPlan>.Success(plan);
    }

    private string RenderCSharp(ReadPropertyContractResult contract, string name, bool includeConstructor)
    {
        var identifier = rules.Escape(contract.Name);
        var declarations = contract.Properties.Select(CSharpProperty);
        var properties = string.Join("\n", declarations);
        var constructor = includeConstructor ? CSharpConstructor(name, contract.Properties) : "";

        return $"namespace {contract.Namespace};\n\npublic class {name} : {identifier}\n{{\n{properties}{constructor}\n}}\n";
    }

    private string CSharpProperty(InterfaceProperty property)
    {
        var identifier = rules.Escape(property.Name);
        var setter = property.Writable ? "set; " : "";

        return $"    public {property.Type} {identifier} {{ get; {setter}}}";
    }

    private string CSharpConstructor(string name, List<InterfaceProperty> properties)
    {
        var parameters = new List<string>();
        var assignments = new List<string>();

        foreach (var property in properties)
        {
            var parameterName = rules.ParameterName(property.Name);
            var parameter = rules.Escape(parameterName);
            var identifier = rules.Escape(property.Name);
            parameters.Add($"{property.Type} {parameter}");
            assignments.Add($"        this.{identifier} = {parameter};");
        }

        var signature = string.Join(",\n        ", parameters);
        var body = string.Join("\n", assignments);

        return $"\n\n    public {name}(\n        {signature})\n    {{\n{body}\n    }}";
    }

    private string RenderVisualBasic(ReadPropertyContractResult contract, string name, bool includeConstructor)
    {
        var parts = contract.Namespace
            .Split('.')
            .Select(part => $"[{part.TrimStart('@')}]");
        var scope = string.Join(".", parts);
        var declarations = contract.Properties.Select(property => VisualBasicProperty(property, contract.Name));
        var properties = string.Join("\n", declarations);
        var constructor = includeConstructor ? VisualBasicConstructor(contract.Properties) : "";

        return $"Namespace Global.{scope}\n    Public Class [{name}]\n        Implements [{contract.Name}]\n\n"
            + $"{properties}{constructor}\n    End Class\nEnd Namespace\n";
    }

    private string VisualBasicProperty(InterfaceProperty property, string contract)
    {
        var modifier = property.Writable ? "" : "ReadOnly ";
        var type = VisualBasicType(property.Type);

        return $"        Public {modifier}Property [{property.Name}] As {type} Implements [{contract}].[{property.Name}]";
    }

    private string VisualBasicConstructor(List<InterfaceProperty> properties)
    {
        var parameters = new List<string>();
        var assignments = new List<string>();

        foreach (var property in properties)
        {
            var parameter = rules.ParameterName(property.Name);
            var type = VisualBasicType(property.Type);
            parameters.Add($"[{parameter}] As {type}");
            assignments.Add($"            Me.[{property.Name}] = [{parameter}]");
        }

        var signature = string.Join(",\n            ", parameters);
        var body = string.Join("\n", assignments);

        return $"\n\n        Public Sub New(\n            {signature})\n{body}\n        End Sub";
    }

    private string VisualBasicType(string type) => type switch
    {
        "bool" => "Boolean",
        "int" => "Integer",
        "uint" => "UInteger",
        "ushort" => "UShort",
        "ulong" => "ULong",
        "float" => "Single",
        "sbyte" => "SByte",
        _ => char.ToUpperInvariant(type[0]) + type[1..]
    };
}
