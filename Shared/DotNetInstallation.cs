using System.Diagnostics;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EditBear;

internal class DotNetInstallation
{
    public DirectoryInfo? Root()
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return WindowsInstallation();

        var path = RuntimeEnvironment.GetRuntimeDirectory();
        var runtime = new DirectoryInfo(path);

        return runtime.Name == Environment.Version.ToString()
            && runtime.Parent is { Name: "Microsoft.NETCore.App", Parent: { Name: "shared", Parent: { } root } }
            ? root : null;
    }

    private DirectoryInfo? WindowsInstallation()
    {
        // The native host must never take a framework from PATH or the current project
        if (!OperatingSystem.IsWindows())
            return null;

        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        if (!Path.IsPathFullyQualified(programs) || programs.StartsWith(@"\\", StringComparison.Ordinal))
            return null;

        var path = Path.Combine(programs, "dotnet");
        var root = new DirectoryInfo(path);

        for (var directory = root; directory != null; directory = directory.Parent)
        {
            if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return null;
        }

        var host = Path.Combine(path, "dotnet.exe");
        var file = new FileInfo(host);

        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return null;

        var version = FileVersionInfo.GetVersionInfo(host);

        return version.OriginalFilename == ".NET Host" ? root : null;
    }

    public List<string> NetEightReferences()
    {
        var root = Root() ?? throw new IOException("Cannot locate SDK.");
        var packs = Path.Combine(root.FullName, "packs", "Microsoft.NETCore.App.Ref");
        var versions = Directory.GetDirectories(packs, "8.0.*");

        if (versions is not [var pack])
            throw new IOException("Expected one .NET 8 targeting pack.");

        var version = Path.GetFileName(pack);

        if (!Version.TryParse(version, out var parsed) || parsed.Build < 0 || parsed.ToString(3) != version)
            throw new IOException("Invalid .NET 8 targeting pack version.");

        var manifest = Path.Combine(pack, "data", "FrameworkList.xml");
        CheckPath(manifest);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = File.OpenRead(manifest);
        using var reader = XmlReader.Create(stream, settings);
        var list = XElement.Load(reader);

        if ((string?)list.Attribute("FrameworkName") != "Microsoft.NETCore.App" || (string?)list.Attribute("TargetFrameworkVersion") != "8.0")
            throw new IOException("Expected the .NET 8 reference manifest.");

        var entries = list
            .Elements("File")
            .Where(item => (string?)item.Attribute("Type") == "Managed");
        var folder = Path.Combine(pack, "ref", "net8.0");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new List<string>();

        foreach (var entry in entries)
        {
            var file = (string?)entry.Attribute("AssemblyName") + ".dll";

            if (!names.Add(file) || file != Path.GetFileName(file) || (string?)entry.Attribute("Path") != $"ref/net8.0/{file}")
                throw new IOException("Unexpected assembly in the .NET 8 reference manifest.");

            var path = Path.Combine(folder, file);
            CheckPath(path);
            VerifyReference(path, entry);
            paths.Add(path);
        }

        if (!names.Contains("System.Runtime.dll"))
            throw new IOException("Missing .NET 8 System.Runtime reference.");

        return paths;
    }

    private void VerifyReference(string path, XElement entry)
    {
        var identity = AssemblyName.GetAssemblyName(path);
        var token = identity.GetPublicKeyToken();
        var name = (string?)entry.Attribute("AssemblyName");
        var expectedVersion = (string?)entry.Attribute("AssemblyVersion");
        var expectedToken = (string?)entry.Attribute("PublicKeyToken");
        var wrongRuntime = name == "System.Runtime" && identity.Version?.Major != 8;
        var wrongIdentity = identity.Name != name || identity.Version?.ToString() != expectedVersion;
        var wrongToken = token == null || Convert.ToHexStringLower(token) != expectedToken;

        if (wrongRuntime || wrongIdentity || wrongToken)
            throw new IOException($"Unexpected assembly identity for '{name}' in the .NET 8 targeting pack.");
    }

    public List<string> ServiceReferences(bool web)
    {
        var root = Root() ?? throw new DirectoryNotFoundException("Missing .NET installation.");
        var version = Environment.Version.ToString();
        var framework = Path.Combine(root.FullName, "shared", "Microsoft.AspNetCore.App", version);
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, framework);
        var underProject = !Path.IsPathRooted(relative) && !relative.StartsWith(".." + Path.DirectorySeparatorChar, SourcePaths.Comparison);

        if (underProject)
            throw new IOException("Expected framework assemblies outside the current project.");

        var files = new List<string> { "Microsoft.Extensions.DependencyInjection.Abstractions.dll", "Microsoft.Extensions.DependencyInjection.dll" };

        if (web)
            files.AddRange(["Microsoft.AspNetCore.dll", "Microsoft.Extensions.Hosting.Abstractions.dll"]);

        var paths = new List<string>();

        foreach (var file in files)
        {
            var path = Path.Combine(framework, file);
            CheckPath(path);
            var info = FileVersionInfo.GetVersionInfo(path);
            var product = info.ProductVersion?.Split('+')[0];

            if (info.OriginalFilename != file || product != version)
                throw new IOException($"Unexpected version of '{file}' in the ASP.NET Core runtime.");

            paths.Add(path);
        }

        return paths;
    }

    private void CheckPath(string path)
    {
        for (FileSystemInfo? entry = new FileInfo(path); entry != null; entry = Directory.GetParent(entry.FullName))
        {
            if (!entry.Exists || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException($"Missing or linked .NET reference path '{entry.FullName}'.");
        }
    }
}
