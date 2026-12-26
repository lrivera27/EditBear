namespace EditBear.Generation;

public class ImplementationBuilder(GenerationRules rules)
{
    public string Build(ReadPropertyContractResult source, string name, bool constructor, bool vb)
    {
        var scope = source.Namespace;
        var contract = source.Name;
        var properties = source.Properties;
        var declarations = properties.Select(x => Declaration(x, contract, vb));
        var fields = string.Join("\n", declarations);
        var initialize = constructor ? Constructor(name, properties, vb) : "";

        if (vb)
        {
            var parts = scope
                .Split('.')
                .Select(x => $"[{x.TrimStart('@')}]");

            return $"Namespace Global.{string.Join(".", parts)}\n    Public Class [{name}]\n        Implements [{contract}]\n\n"
                + $"{fields}{initialize}\n    End Class\nEnd Namespace\n";
        }

        var identifier = rules.Escape(contract);

        return $"namespace {scope};\n\npublic class {name} : {identifier}\n{{\n{fields}{initialize}\n}}\n";
    }

    private string Declaration(InterfaceProperty property, string contract, bool vb)
    {
        if (vb)
        {
            var modifier = property.Writable ? "" : "ReadOnly ";
            var type = VisualBasicType(property.Type);

            return $"        Public {modifier}Property [{property.Name}] As {type} Implements [{contract}].[{property.Name}]";
        }

        var setter = property.Writable ? "set; " : "";
        var identifier = rules.Escape(property.Name);

        return $"    public {property.Type} {identifier} {{ get; {setter}}}";
    }

    private string Constructor(string name, List<InterfaceProperty> properties, bool vb)
    {
        var parameters = new List<string>();
        var assignments = new List<string>();

        foreach (var property in properties)
        {
            var parameterName = rules.ParameterName(property.Name);

            if (vb)
            {
                var type = VisualBasicType(property.Type);
                parameters.Add($"[{parameterName}] As {type}");
                assignments.Add($"            Me.[{property.Name}] = [{parameterName}]");

                continue;
            }

            var identifier = rules.Escape(property.Name);
            var parameter = rules.Escape(parameterName);
            parameters.Add($"{property.Type} {parameter}");
            assignments.Add($"        this.{identifier} = {parameter};");
        }

        var body = string.Join("\n", assignments);

        if (vb)
            return $"\n\n        Public Sub New(\n            {string.Join(",\n            ", parameters)})\n{body}\n        End Sub";

        return $"\n\n    public {name}(\n        {string.Join(",\n        ", parameters)})\n    {{\n{body}\n    }}";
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
