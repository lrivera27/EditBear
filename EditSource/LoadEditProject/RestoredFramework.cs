using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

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

    public static RestoredFramework? Open(XElement settings)
    {
        var targets = settings.Elements("PropertyGroup").Elements("TargetFramework").ToList();
        if (targets is not [var target])
        {
            return null;
        }

        var name = target.Value.Trim();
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

    internal CSharpCompilation Bind(CSharpCompilation source)
    {
        return Name == "net10.0" ? source : source.WithReferences(_references);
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

        var assemblies = list.Elements("File").Where(item => (string?)item.Attribute("Type") == "Managed");
        foreach (var entry in assemblies)
        {
            if (!AddAssembly(directory, entry))
            {
                return false;
            }
        }

        return InstalledAssembly("System.Runtime.dll")?.Version?.Major == 8;
    }

    private bool AddAssembly(DirectoryInfo directory, XElement entry)
    {
        var file = (string?)entry.Attribute("AssemblyName") + ".dll";
        if ((string?)entry.Attribute("Path") != $"ref/{Name}/{file}" || LocalReference.FileIn(directory, file) is not { } assembly)
        {
            return false;
        }

        var identity = AssemblyName.GetAssemblyName(assembly.FullName);
        var token = identity.GetPublicKeyToken();
        if (identity.Name + ".dll" != file || identity.Version?.ToString() != (string?)entry.Attribute("AssemblyVersion")
            || token == null || Convert.ToHexStringLower(token) != (string?)entry.Attribute("PublicKeyToken")
            || !_identities.TryAdd(file, identity))
        {
            return false;
        }

        var metadata = MetadataReference.CreateFromFile(assembly.FullName);
        _references.Add(metadata);
        return true;
    }
}
