using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class RestoredPackages(DirectoryInfo cache, JsonElement libraries, RestoredFramework framework)
{
    internal static RestoredPackages? Open(JsonElement assets, JsonElement restore, RestoredFramework framework)
    {
        // The restore record can confirm a trusted cache. It cannot choose where we read files
        var path = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (string.IsNullOrEmpty(path))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            path = Path.Combine(home, ".nuget", "packages");
        }

        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || path.StartsWith("//"))
        {
            return null;
        }

        var root = new DirectoryInfo(path);
        var expected = Path.TrimEndingDirectorySeparator(root.FullName);
        var actual = restore.GetProperty("packagesPath").GetString();
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (actual == null || !expected.Equals(Path.TrimEndingDirectorySeparator(actual), comparison)
            || !assets.GetProperty("packageFolders").TryGetProperty(actual, out _) || LocalReference.HasLinkedAncestor(root))
        {
            return null;
        }

        var packages = assets.GetProperty("libraries");
        return new RestoredPackages(root, packages, framework);
    }

    internal List<MetadataReference>? Read(List<JsonProperty> packages)
    {
        // Each package can hold two streams and an archive. Bound concurrent reads and keep restore order
        const int maximumReaders = 4;
        var options = new ParallelOptions { MaxDegreeOfParallelism = maximumReaders };
        var results = new List<RestoredAssembly>?[packages.Count];
        Parallel.For(0, packages.Count, options, index =>
        {
            try
            {
                results[index] = ReadPackage(packages[index]);
            }
            catch (Exception error) when (LocalReference.CannotRead(error))
            {
                results[index] = null;
            }
        });

        var references = new List<MetadataReference>();
        var seen = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var result in results)
        {
            if (result == null || !Merge(result, seen, references))
            {
                return null;
            }
        }

        return references;
    }

    private static bool Merge(
        List<RestoredAssembly> assemblies,
        Dictionary<string, byte[]> seen,
        List<MetadataReference> references)
    {
        // TestHost and ObjectModel can both ship the exact same assembly
        foreach (var assembly in assemblies)
        {
            if (seen.TryGetValue(assembly.Name, out var previous) && !assembly.Digest.AsSpan().SequenceEqual(previous))
            {
                return false;
            }

            if (seen.TryAdd(assembly.Name, assembly.Digest) && assembly.Reference != null)
            {
                references.Add(assembly.Reference);
            }
        }

        return true;
    }

    private List<RestoredAssembly>? ReadPackage(JsonProperty package)
    {
        var key = package.Name.ToLowerInvariant();
        var library = libraries.GetProperty(package.Name);
        if (package.Value.GetProperty("type").GetString() != "package" || library.GetProperty("type").GetString() != "package"
            || library.GetProperty("path").GetString() != key || key.Split('/') is not [var id, var version])
        {
            return null;
        }

        // Build-only packages and compile placeholders contribute no managed references
        if (!package.Value.TryGetProperty("compile", out var compile))
        {
            return [];
        }

        var entries = compile.EnumerateObject().Where(item => !item.Name.EndsWith("/_._", StringComparison.Ordinal)).ToList();
        if (entries.Count == 0)
        {
            return [];
        }

        var folder = LocalReference.Child(cache, id);
        if (folder == null || LocalReference.Child(folder, version) is not { } directory)
        {
            return null;
        }

        var name = $"{id}.{version}.nupkg";
        var stamp = LocalReference.FileIn(directory, name + ".sha512");
        var file = LocalReference.FileIn(directory, name);
        var metadata = LocalReference.FileIn(directory, ".nupkg.metadata");
        if (file == null || stamp is not { Length: <= 128 } || metadata is not { Length: <= 65536 })
        {
            return null;
        }

        // NuGet's content hash and the on-disk archive hash can differ for signed packages
        using var receipt = LocalReference.ReadJson(metadata);
        var hash = library.GetProperty("sha512").GetString();
        if (string.IsNullOrEmpty(hash) || receipt.RootElement.GetProperty("contentHash").GetString() != hash)
        {
            return null;
        }

        using var input = file.OpenRead();
        var fingerprint = SHA512.HashData(input);
        if (Convert.ToBase64String(fingerprint) != File.ReadAllText(stamp.FullName).Trim())
        {
            return null;
        }

        input.Position = 0;
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        var listed = library.GetProperty("files").EnumerateArray().Select(value => value.GetString()).ToHashSet();
        var assemblies = new List<RestoredAssembly>();
        foreach (var entry in entries)
        {
            if (!listed.Contains(entry.Name) || ReadAssembly(directory, archive, entry) is not { } assembly)
            {
                return null;
            }

            assemblies.Add(assembly);
        }

        return assemblies;
    }

    private RestoredAssembly? ReadAssembly(DirectoryInfo directory, ZipArchive archive, JsonProperty entry)
    {
        if (entry.Name.Split('/') is not ["ref" or "lib", var target, var name]
            || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            || entry.Value.TryGetProperty("aliases", out _))
        {
            return null;
        }

        var kind = entry.Name.StartsWith("ref/", StringComparison.Ordinal) ? "ref" : "lib";
        var folder = LocalReference.Child(directory, kind);
        if (folder == null || LocalReference.Child(folder, target) is not { } location)
        {
            return null;
        }

        var assembly = LocalReference.FileIn(location, name);
        var packed = archive.GetEntry(entry.Name);
        if (assembly == null || packed == null || assembly.Length != packed.Length)
        {
            return null;
        }

        using var input = assembly.OpenRead();
        var digest = SHA256.HashData(input);
        using var expected = packed.Open();
        var original = SHA256.HashData(expected);
        if (!digest.AsSpan().SequenceEqual(original))
        {
            return null;
        }

        var identity = AssemblyName.GetAssemblyName(assembly.FullName);
        if (identity.Name + ".dll" != name)
        {
            return null;
        }

        var result = new RestoredAssembly { Name = name, Digest = digest };
        if (framework.InstalledAssembly(name) is { } installed)
        {
            return CoveredByPack(identity, installed) ? result : null;
        }

        input.Position = 0;
        result.Reference = MetadataReference.CreateFromStream(input, filePath: assembly.FullName);
        return result;
    }

    private static bool CoveredByPack(AssemblyName package, AssemblyName installed)
    {
        // A transitive package may also ship an older copy of a framework assembly
        var token = package.GetPublicKeyToken();
        var expectedToken = installed.GetPublicKeyToken();
        return token != null && expectedToken != null && token.AsSpan().SequenceEqual(expectedToken)
            && package.Version <= installed.Version && package.CultureName == installed.CultureName;
    }
}
