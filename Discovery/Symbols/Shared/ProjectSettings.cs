using System.Xml.Linq;

namespace EditBear.Discovery.Symbols;

public class ProjectSettings
{
    public bool IsSupported(XElement project)
    {
        return IsPlainSdkProject(project) && HasSupportedProperties(project);
    }

    private bool IsPlainSdkProject(XElement root)
    {
        if (root.Name != "Project" || root.Attribute("Sdk")?.Value != "Microsoft.NET.Sdk")
            return false;

        var attributeCount = root
            .Attributes()
            .Count();

        if (attributeCount != 1)
            return false;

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
            return false;

        var invalidImports = root
            .Descendants("ImplicitUsings")
            .Any(node => node.Value is not ("enable" or "disable" or "true" or "false"));

        if (invalidImports)
            return false;

        var invalidNullable = root
            .Descendants("Nullable")
            .Any(node => node.Value is not ("enable" or "disable" or "annotations" or "warnings"));

        if (invalidNullable)
            return false;

        return root
            .Elements("PropertyGroup")
            .All(IsSupportedGroup);
    }

    private bool IsSupportedGroup(XElement group)
    {
        if (group.HasAttributes)
            return false;

        return group
            .Elements()
            .All(IsSupportedProperty);
    }

    private bool IsSupportedProperty(XElement property)
    {
        return !property.HasAttributes && !property.HasElements &&
            property.Name.LocalName is "TargetFramework" or "ImplicitUsings" or "Nullable";
    }
}
