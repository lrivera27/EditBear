using System.Xml.Linq;
using EditBear.ResolveSymbol;

namespace EditBear.EditSource;

internal class EditProjectSources
{
    // A batch can mix targets. Share only verified framework metadata, never project or package references
    private readonly Dictionary<string, RestoredFramework> _frameworks = new(StringComparer.Ordinal);

    public SourceCompilation Host { get; } = new();

    public RestoredFramework? ResolveFramework(XElement settings)
    {
        var targets = settings.Elements("PropertyGroup").Elements("TargetFramework").ToList();
        if (targets is not [var target])
        {
            return null;
        }

        var name = target.Value.Trim();
        if (_frameworks.TryGetValue(name, out var framework))
        {
            return framework;
        }

        var loaded = RestoredFramework.Open(name);
        if (loaded == null)
        {
            return null;
        }

        _frameworks.Add(name, loaded);
        return loaded;
    }
}
