using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public static class TestAttributeExtensions
{
    public static string Marker(this AttributeSyntax attribute)
    {
        return attribute.Name
            .ToString()
            .Split('.')
            .Last()
            .Replace("Attribute", "");
    }
}
