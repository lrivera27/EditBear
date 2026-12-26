namespace EditBear.Generation;

public class VisualBasicPropertyRenderer(GenerationRules rules) : IPropertyImplementationRenderer
{
    public string Render(ReadPropertyContractResult contract, string name, bool includeConstructor)
    {
        var parts = contract.Namespace
            .Split('.')
            .Select(part => $"[{part.TrimStart('@')}]");
        var scope = string.Join(".", parts);
        var declarations = contract.Properties.Select(property => Property(property, contract.Name));
        var properties = string.Join("\n", declarations);
        var constructor = includeConstructor ? Constructor(contract.Properties) : "";

        return $"Namespace Global.{scope}\n    Public Class [{name}]\n        Implements [{contract.Name}]\n\n"
            + $"{properties}{constructor}\n    End Class\nEnd Namespace\n";
    }

    private string Property(InterfaceProperty property, string contract)
    {
        var modifier = property.Writable ? "" : "ReadOnly ";
        var type = VisualBasicType(property.Type);

        return $"        Public {modifier}Property [{property.Name}] As {type} Implements [{contract}].[{property.Name}]";
    }

    private string Constructor(List<InterfaceProperty> properties)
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
