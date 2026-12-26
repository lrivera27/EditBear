using EditBear.Writing;

namespace EditBear.Generation;

public class PlanPropertyImplementationsUseCase(GenerationRules rules)
    : IUseCase<PlanPropertyImplementationsRequest, GenerationPlan>
{
    public Result<GenerationPlan> Execute(PlanPropertyImplementationsRequest request)
    {
        // Read-only properties require a constructor in every implementation
        var contract = request.Contract;
        var includeConstructor = request.Constructor || contract.Properties.Any(property => !property.Writable);

        // Reserve the contract and property names before checking output names
        var names = contract.Properties
            .Select(property => property.Name)
            .Append(contract.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changes = new List<SourceChange>();

        // Generate each class in argument order and stop at the first invalid destination
        foreach (var path in request.Outputs)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var extension = Path
                .GetExtension(path)
                .ToLowerInvariant();
            var validName = rules.ClassName(name) && names.Add(name);
            var validDestination = extension is ".cs" or ".vb" && !path.StartsWith("--");

            if (!validName || !validDestination)
                return new Result<GenerationPlan>.Failure($"Invalid implementation destination: {path}");

            var text = extension == ".vb"
                ? GenerateVisualBasic(contract, name, includeConstructor)
                : GenerateCSharp(contract, name, includeConstructor);
            changes.Add(new SourceChange { Path = path, Text = text });
        }

        // Count generated properties across all outputs and preserve the source snapshot
        var count = contract.Properties.Count * changes.Count;
        var plan = new GenerationPlan
        {
            Changes = changes,
            PropertyCount = count,
            ConstructorAssignments = includeConstructor ? count : 0,
            ContractPath = request.ContractPath,
            OriginalContract = contract.Source
        };

        return new Result<GenerationPlan>.Success(plan);
    }

    private string GenerateCSharp(ReadPropertyContractResult contract, string name, bool includeConstructor)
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

    private string GenerateVisualBasic(ReadPropertyContractResult contract, string name, bool includeConstructor)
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
