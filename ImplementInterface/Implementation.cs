using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ImplementInterface;

internal class Implementation
{
    private static readonly Dictionary<string, string> VisualBasicTypes = new()
    {
        ["bool"] = "Boolean", ["byte"] = "Byte", ["sbyte"] = "SByte", ["char"] = "Char",
        ["short"] = "Short", ["ushort"] = "UShort", ["int"] = "Integer", ["uint"] = "UInteger",
        ["long"] = "Long", ["ulong"] = "ULong", ["float"] = "Single", ["double"] = "Double",
        ["decimal"] = "Decimal", ["string"] = "String", ["object"] = "Object",
    };

    private readonly List<string> _namespace;
    private readonly string _contract;
    private readonly List<PropertyDeclarationSyntax> _properties;
    public bool HasConstructor { get; }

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

    public static bool Supports(PropertyDeclarationSyntax property)
    {
        if (!VisualBasicTypes.ContainsKey(property.Type.ToString()) || property.Modifiers.Count != 0
            || property.ExplicitInterfaceSpecifier != null || property.Initializer != null
            || property.AccessorList is not { Accessors: var accessors })
        {
            return false;
        }

        if (accessors.Any(a => a.Modifiers.Count > 0 || a.Body != null || a.ExpressionBody != null))
        {
            return false;
        }

        return accessors.Select(a => a.Kind()).ToList() is
            [SyntaxKind.GetAccessorDeclaration] or
            [SyntaxKind.GetAccessorDeclaration, SyntaxKind.SetAccessorDeclaration] or
            [SyntaxKind.SetAccessorDeclaration, SyntaxKind.GetAccessorDeclaration];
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
            var initial = HasConstructor ? string.Empty : property.Type.ToString() switch
            {
                "string" => " = string.Empty;",
                "object" => " = new object();",
                _ => string.Empty,
            };
            lines.Add($"    public {property.Type} {property.Identifier} {{ {access} }}{initial}");
        }

        if (HasConstructor)
        {
            lines.Add(string.Empty);
            lines.Add($"    public {name}(");
            lines.Add(string.Join(",\n", _properties.Select(p => $"        {p.Type} {Parameter(p)}")) + ")");
            lines.Add("    {");
            lines.AddRange(_properties.Select(p => $"        this.{p.Identifier} = {Parameter(p)};"));
            lines.Add("    }");
        }

        lines.Add("}");
        return string.Join('\n', lines) + "\n";
    }

    public string VisualBasic(string name)
    {
        var scope = string.Join('.', _namespace.Select(Escape));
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
            var type = VisualBasicTypes[property.Type.ToString()];
            var initial = HasConstructor ? string.Empty : type switch
            {
                "String" => " = String.Empty",
                "Object" => " = New Object()",
                _ => string.Empty,
            };
            lines.Add($"        Public {access}Property {identifier} As {type}{initial} Implements {contract}.{identifier}");
        }

        if (HasConstructor)
        {
            var parameters = _properties.Select(p => $"            {Escape(Parameter(p))} As {VisualBasicTypes[p.Type.ToString()]}");
            lines.Add(string.Empty);
            lines.Add("        Public Sub New(");
            lines.Add(string.Join(",\n", parameters) + ")");
            lines.AddRange(_properties.Select(p => $"            Me.{Escape(p.Identifier.Text)} = {Escape(Parameter(p))}"));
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
