using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.EditSource;

internal static class PropertyTypes
{
    internal static IReadOnlyDictionary<string, string> VisualBasicTypes { get; } = new Dictionary<string, string>()
    {
        ["bool"] = "Boolean", ["byte"] = "Byte", ["sbyte"] = "SByte", ["char"] = "Char",
        ["short"] = "Short", ["ushort"] = "UShort", ["int"] = "Integer", ["uint"] = "UInteger",
        ["long"] = "Long", ["ulong"] = "ULong", ["float"] = "Single", ["double"] = "Double",
        ["decimal"] = "Decimal", ["string"] = "String", ["object"] = "Object",
    };

    internal static bool SupportsInterfaceProperty(PropertyDeclarationSyntax property)
    {
        var typeName = property.Type.ToString();
        if (!VisualBasicTypes.ContainsKey(typeName) || property.Modifiers.Count != 0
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
}
