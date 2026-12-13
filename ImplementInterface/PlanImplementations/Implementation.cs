using static EditBear.EditSource.PropertyTypes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ImplementInterface;

internal class Implementation
{
    private readonly List<string> _namespace;
    private readonly string _contract;
    private readonly List<PropertyDeclarationSyntax> _properties;
    public bool HasConstructor { get; }
    public int PropertyCount => _properties.Count;

    public Implementation(
        BaseNamespaceDeclarationSyntax scope,
        InterfaceDeclarationSyntax contract,
        List<PropertyDeclarationSyntax> properties,
        bool constructor)
    {
        _namespace = scope.Name.DescendantTokens()
            .Where(token => token.IsKind(SyntaxKind.IdentifierToken))
            .Select(token => token.Text).ToList();
        _contract = contract.Identifier.Text;
        _properties = properties;
        HasConstructor = constructor || properties.Any(ReadOnly);
    }

    public string CSharp(string name)
    {
        var lines = new List<string>
        {
            $"namespace {string.Join('.', _namespace)};",
            string.Empty,
            $"public class {name} : {_contract}",
            "{",
        };
        foreach (var property in _properties)
        {
            var access = ReadOnly(property) ? "get;" : "get; set;";
            lines.Add($"    public {property.Type} {property.Identifier} {{ {access} }}");
        }

        if (HasConstructor)
        {
            var parameters = _properties.Select(p => $"        {p.Type} {Parameter(p)}");
            var assignments = _properties.Select(p => $"        this.{p.Identifier} = {Parameter(p)};");

            lines.Add(string.Empty);
            lines.Add($"    public {name}(");
            lines.Add(string.Join(",\n", parameters) + ")");
            lines.Add("    {");
            lines.AddRange(assignments);
            lines.Add("    }");
        }

        lines.Add("}");
        return string.Join('\n', lines) + "\n";
    }

    public string VisualBasic(string name)
    {
        var segments = _namespace.Select(Escape);
        var scope = string.Join('.', segments);
        var contract = Escape(_contract);
        var lines = new List<string>
        {
            $"Namespace Global.{scope}",
            $"    Public Class [{name}]",
            $"        Implements {contract}",
            string.Empty,
        };
        foreach (var property in _properties)
        {
            var access = ReadOnly(property) ? "ReadOnly " : string.Empty;
            var identifier = Escape(property.Identifier.Text);
            var sourceType = property.Type.ToString();
            var type = VisualBasicTypes[sourceType];
            lines.Add($"        Public {access}Property {identifier} As {type} Implements {contract}.{identifier}");
        }

        if (HasConstructor)
        {
            var parameters = _properties.Select(property =>
            {
                var parameter = Parameter(property);
                var sourceType = property.Type.ToString();
                return $"            {Escape(parameter)} As {VisualBasicTypes[sourceType]}";
            });
            var assignments = _properties.Select(property =>
            {
                var parameter = Parameter(property);
                return $"            Me.{Escape(property.Identifier.Text)} = {Escape(parameter)}";
            });

            lines.Add(string.Empty);
            lines.Add("        Public Sub New(");
            lines.Add(string.Join(",\n", parameters) + ")");
            lines.AddRange(assignments);
            lines.Add("        End Sub");
        }

        lines.Add("    End Class");
        lines.Add("End Namespace");
        return string.Join('\n', lines) + "\n";
    }

    private static bool ReadOnly(PropertyDeclarationSyntax property)
    {
        return property.AccessorList!.Accessors.Count == 1;
    }

    private static string Parameter(PropertyDeclarationSyntax property)
    {
        var name = property.Identifier.ValueText;
        var parameter = char.ToLowerInvariant(name[0]) + name[1..];
        return SyntaxFacts.GetKeywordKind(parameter) == SyntaxKind.None ? parameter : "@" + parameter;
    }

    private static string Escape(string identifier)
    {
        return $"[{identifier.TrimStart('@')}]";
    }
}
