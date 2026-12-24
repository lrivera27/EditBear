using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class RestoredFramework
{
    private const string PackName = "Microsoft.NETCore.App.Ref";
    private readonly Dictionary<string, AssemblyName> _identities = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<MetadataReference> _references = [];

    private RestoredFramework(string name)
    {
        Name = name;
    }

    public string Name { get; }
    internal bool UsesTargetingPack => _references.Count > 0;

    public static RestoredFramework? Open(string name)
    {
        if (name == "net10.0")
        {
            return new RestoredFramework(name);
        }

        if (name != "net8.0" || FindPack() is not { } pack)
        {
            return null;
        }

        var framework = new RestoredFramework(name);
        return framework.ReadPack(pack) ? framework : null;
    }

    internal SourceCompilation CreateSources(SourceCompilation host)
    {
        return UsesTargetingPack ? new SourceCompilation(_references) : host;
    }

    internal AssemblyName? InstalledAssembly(string file)
    {
        return _identities.GetValueOrDefault(file);
    }

    private static DirectoryInfo? FindPack()
    {
        var root = DotNetInstallation.Root();
        if (root == null || LocalReference.HasLinkedAncestor(root)
            || LocalReference.Child(root, "packs") is not { } packs || LocalReference.Child(packs, PackName) is not { } folder)
        {
            return null;
        }

        var versions = folder.EnumerateDirectories("8.0.*").Take(2).ToList();
        if (versions is not [var pack] || LocalReference.Linked(pack) || !Version.TryParse(pack.Name, out var version)
            || version.Build < 0 || version.ToString(3) != pack.Name)
        {
            return null;
        }

        return pack;
    }

    private bool ReadPack(DirectoryInfo pack)
    {
        if (LocalReference.Child(pack, "data") is not { } data
            || LocalReference.FileIn(data, "FrameworkList.xml") is not { } manifest
            || LocalReference.Child(pack, "ref") is not { } folder
            || LocalReference.Child(folder, Name) is not { } directory)
        {
            return false;
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = manifest.OpenRead();
        using var reader = XmlReader.Create(stream, settings);
        var list = XElement.Load(reader);
        if ((string?)list.Attribute("FrameworkName") != "Microsoft.NETCore.App"
            || (string?)list.Attribute("TargetFrameworkVersion") != "8.0")
        {
            return false;
        }

        var entries = list.Elements("File").Where(item => (string?)item.Attribute("Type") == "Managed").ToList();
        var assemblies = LocalReference.ReadInOrder(entries, entry => ReadAssembly(directory, entry));
        foreach (var assembly in assemblies)
        {
            if (assembly == null || !_identities.TryAdd(assembly.FileName, assembly.Identity))
            {
                return false;
            }

            _references.Add(assembly.Reference);
        }

        return InstalledAssembly("System.Runtime.dll")?.Version?.Major == 8;
    }

    private FrameworkAssembly? ReadAssembly(DirectoryInfo directory, XElement entry)
    {
        var file = (string?)entry.Attribute("AssemblyName") + ".dll";
        if ((string?)entry.Attribute("Path") != $"ref/{Name}/{file}" || LocalReference.FileIn(directory, file) is not { } assembly)
        {
            return null;
        }

        var identity = AssemblyName.GetAssemblyName(assembly.FullName);
        var token = identity.GetPublicKeyToken();
        if (identity.Name + ".dll" != file || identity.Version?.ToString() != (string?)entry.Attribute("AssemblyVersion")
            || token == null || Convert.ToHexStringLower(token) != (string?)entry.Attribute("PublicKeyToken"))
        {
            return null;
        }

        var metadata = MetadataReference.CreateFromFile(assembly.FullName);
        return new FrameworkAssembly(identity, metadata);
    }
}
