using System.Xml.Linq;

namespace EditBear.Discovery.Symbols;

internal static class ProjectImportExtensions
{
    public static bool UsesImplicitUsings(this XElement project)
    {
        return project
            .Descendants("ImplicitUsings")
            .Any(node => node.Value is "enable" or "true");
    }
}
