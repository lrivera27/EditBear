namespace EditBear.Generation;

public class CSharpPropertyRenderer(GenerationRules rules) : IPropertyImplementationRenderer
{
    public string Render(ReadPropertyContractResult contract, string name, bool includeConstructor)
    {
        var identifier = rules.Escape(contract.Name);
        var declarations = contract.Properties.Select(Property);
        var properties = string.Join("\n", declarations);
        var constructor = includeConstructor ? Constructor(name, contract.Properties) : "";

        return $"namespace {contract.Namespace};\n\npublic class {name} : {identifier}\n{{\n{properties}{constructor}\n}}\n";
    }

    private string Property(InterfaceProperty property)
    {
        var identifier = rules.Escape(property.Name);
        var setter = property.Writable ? "set; " : "";

        return $"    public {property.Type} {identifier} {{ get; {setter}}}";
    }

    private string Constructor(string name, List<InterfaceProperty> properties)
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
}
