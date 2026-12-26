using System.Xml.Linq;

namespace EditBear.Discovery.Symbols;

public class ProjectSettings
{
    public bool UsesImplicitUsings(string path)
    {
        if (!path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var root = XElement.Load(path);

        return UsesImplicitUsings(root);
    }

    public bool UsesImplicitUsings(XElement root)
    {
        return root.Descendants("ImplicitUsings").Any(node => node.Value is "enable" or "true");
    }

    public string? Validate(XElement root, bool caller)
    {
        if (!IsPlainSdkProject(root) || !HasSupportedProperties(root))
        {
            return "Expected plain net10.0 Microsoft.NET.Sdk settings.";
        }

        var groups = root.Elements("ItemGroup").ToList();
        var items = groups.Elements().ToList();

        if (!caller)
        {
            return items.Count == 0 ? null : "Library cannot have further references.";
        }

        if (groups.Any(group => group.HasAttributes) || items.Count != 1 ||
            items[0].Name != "ProjectReference" || items[0].HasElements || items[0].Attributes().Count() != 1 ||
            items[0].Attribute("Include") == null)
        {
            return "Expected one unconditional ProjectReference.";
        }

        return null;
    }

    private bool IsPlainSdkProject(XElement root)
    {
        return root.Name == "Project"
            && root.Attributes().Count() == 1
            && root.Attribute("Sdk")?.Value == "Microsoft.NET.Sdk"
            && root.Elements().All(node => node.Name == "PropertyGroup" || node.Name == "ItemGroup");
    }

    private bool HasSupportedProperties(XElement root)
    {
        var frameworks = root.Descendants("TargetFramework").ToList();

        if (frameworks.Count != 1 || frameworks[0].Value != "net10.0")
        {
            return false;
        }

        if (root.Descendants("ImplicitUsings").Any(node => node.Value is not ("enable" or "disable" or "true" or "false")))
        {
            return false;
        }

        if (root.Descendants("Nullable").Any(node => node.Value is not ("enable" or "disable" or "annotations" or "warnings")))
        {
            return false;
        }

        return root.Elements("PropertyGroup").All(group => !group.HasAttributes && group.Elements().All(IsSupportedProperty));
    }

    private bool IsSupportedProperty(XElement property)
    {
        return !property.HasAttributes && !property.HasElements &&
            property.Name.LocalName is "TargetFramework" or "ImplicitUsings" or "Nullable";
    }
}
