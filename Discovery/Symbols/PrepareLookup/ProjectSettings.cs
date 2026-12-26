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
        return root
            .Descendants("ImplicitUsings")
            .Any(node => node.Value is "enable" or "true");
    }

    public string? Validate(XElement root, bool caller)
    {
        if (!IsPlainSdkProject(root) || !HasSupportedProperties(root))
        {
            return "Expected plain net10.0 Microsoft.NET.Sdk settings.";
        }

        var groups = root
            .Elements("ItemGroup")
            .ToList();
        var items = groups
            .Elements()
            .ToList();

        if (!caller)
        {
            return items.Count == 0 ? null : "Library cannot have further references.";
        }

        var conditionalGroup = groups.Any(group => group.HasAttributes);

        if (conditionalGroup || items.Count != 1 || !IsProjectReference(items[0]))
        {
            return "Expected one unconditional ProjectReference.";
        }

        return null;
    }

    private bool IsPlainSdkProject(XElement root)
    {
        if (root.Name != "Project" || root.Attribute("Sdk")?.Value != "Microsoft.NET.Sdk")
        {
            return false;
        }

        var attributeCount = root
            .Attributes()
            .Count();

        if (attributeCount != 1)
        {
            return false;
        }

        return root
            .Elements()
            .All(node => node.Name == "PropertyGroup" || node.Name == "ItemGroup");
    }

    private bool HasSupportedProperties(XElement root)
    {
        var frameworks = root
            .Descendants("TargetFramework")
            .ToList();

        if (frameworks.Count != 1 || frameworks[0].Value != "net10.0")
        {
            return false;
        }

        var invalidImports = root
            .Descendants("ImplicitUsings")
            .Any(node => node.Value is not ("enable" or "disable" or "true" or "false"));

        if (invalidImports)
        {
            return false;
        }

        var invalidNullable = root
            .Descendants("Nullable")
            .Any(node => node.Value is not ("enable" or "disable" or "annotations" or "warnings"));

        if (invalidNullable)
        {
            return false;
        }

        return root
            .Elements("PropertyGroup")
            .All(IsSupportedGroup);
    }

    private bool IsSupportedGroup(XElement group)
    {
        if (group.HasAttributes)
        {
            return false;
        }

        return group
            .Elements()
            .All(IsSupportedProperty);
    }

    private bool IsSupportedProperty(XElement property)
    {
        return !property.HasAttributes && !property.HasElements &&
            property.Name.LocalName is "TargetFramework" or "ImplicitUsings" or "Nullable";
    }

    private bool IsProjectReference(XElement item)
    {
        if (item.Name != "ProjectReference" || item.HasElements)
        {
            return false;
        }

        var attributeCount = item
            .Attributes()
            .Count();

        return attributeCount == 1 && item.Attribute("Include") != null;
    }
}
