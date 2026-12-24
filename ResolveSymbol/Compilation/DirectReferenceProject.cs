using System.Xml;
using System.Xml.Linq;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.ResolveSymbol;

internal static class DirectReferenceProject
{
    public static CompilationLoad Load(string path)
    {
        try
        {
            var caller = LocalProject(path, Environment.CurrentDirectory);
            if (caller?.DirectoryName is not { } directory)
            {
                return Failure("Choose a local .csproj under the working directory without links or inherited build settings.");
            }

            var project = Read(caller);
            if (project == null || project.Elements("ItemGroup").ToList() is not [var group]
                || group.HasAttributes || group.Elements().ToList() is not [var reference]
                || reference.Name != "ProjectReference" || reference.HasElements || reference.Value.Trim().Length != 0
                || reference.Attributes().ToList() is not [var include] || include.Name != "Include")
            {
                return Failure("Choose a simple net10.0 SDK project with exactly one unconditional ProjectReference.");
            }

            var dependency = LocalProject(include.Value, directory);
            if (dependency == null || dependency.DirectoryName == caller.DirectoryName
                || dependency.Name.Equals(caller.Name, StringComparison.OrdinalIgnoreCase))
            {
                return Failure("Choose a distinct local ProjectReference inside the working directory without links or inherited build settings.");
            }

            var library = Read(dependency);
            if (library == null || library.Elements("ItemGroup").Any())
            {
                return Failure("The referenced project must be a simple net10.0 SDK project without further references.");
            }

            var sources = new SourceCompilation();
            var linked = Compile(dependency, library, sources);
            if (linked.Compilation == null)
            {
                return linked;
            }

            // Preserve accessibility and overload resolution across the real assembly boundary
            var source = linked.Compilation.ToMetadataReference();
            return Compile(caller, project, sources, source);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or XmlException or BadImageFormatException)
        {
            return Failure($"Cannot verify the direct project reference. {error.Message}");
        }
    }

    internal static FileInfo? LocalProject(string path, string directory, string? boundary = null)
    {
        var local = path.Replace('\\', '/');
        if (Path.IsPathRooted(local) || local.IndexOfAny([':', '*', '?', '$', '%', ';', '@']) >= 0
            || !local.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // Check every component before following it. Normalizing first can conceal a link followed by ..
        var current = directory;
        var parts = local.Split('/');
        foreach (var part in parts.SkipLast(1))
        {
            if (part == "..")
            {
                if (current == (boundary ?? Environment.CurrentDirectory) || Path.GetDirectoryName(current) is not { } parent)
                {
                    return null;
                }

                current = parent;
                continue;
            }

            if (part == ".")
            {
                continue;
            }

            if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' '))
            {
                return null;
            }

            current = Path.Combine(current, part);
            var child = new DirectoryInfo(current);
            if (!child.Exists || child.Attributes.HasFlag(FileAttributes.ReparsePoint) || SourceFiles.IsCheckoutRoot(child))
            {
                return null;
            }
        }

        var full = Path.Combine(current, parts[^1]);
        var file = new FileInfo(full);
        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return null;
        }

        for (var scope = file.Directory; scope != null; scope = scope.Parent)
        {
            if (File.Exists(Path.Combine(scope.FullName, "Directory.Build.props"))
                || File.Exists(Path.Combine(scope.FullName, "Directory.Build.targets"))
                || File.Exists(Path.Combine(scope.FullName, "Directory.Packages.props")))
            {
                return null;
            }
        }

        return file;
    }

    internal static XElement? Read(FileInfo file, bool allowTestProperties = false, bool restored = false)
    {
        using var stream = file.OpenRead();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(stream, settings);
        var project = XElement.Load(reader, LoadOptions.SetLineInfo);
        if (project.Name != "Project" || project.Attributes().ToList() is not [var sdk]
            || sdk.Name != "Sdk" || sdk.Value != "Microsoft.NET.Sdk"
            || project.Elements().Any(child => child.Name != "PropertyGroup" && child.Name != "ItemGroup")
            || project.Elements("PropertyGroup").Any(group => group.HasAttributes))
        {
            return null;
        }

        var properties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in project.Elements("PropertyGroup").Elements())
        {
            var name = property.Name.LocalName;
            var value = property.Value.Trim();
            var supported = name switch
            {
                "TargetFramework" => value == "net10.0" || restored && value == "net8.0",
                "Nullable" or "ImplicitUsings" => value is "enable" or "disable",
                "LangVersion" when restored => value is "latest" or "default" or "14.0",
                "OutputType" => value is "Exe" or "Library",
                "IsTestProject" or "IsPackable" when allowTestProperties => value is "true" or "false",
                _ => false,
            };
            if (!supported || property.HasAttributes || property.HasElements || !properties.Add(name))
            {
                return null;
            }
        }

        return properties.Contains("TargetFramework") ? project : null;
    }

    internal static CompilationLoad Prepare(
        FileInfo file,
        XElement project,
        SourceCompilation sources,
        bool allowCheckoutRoot = false,
        CSharpCompilation? previous = null)
    {
        if (file.Directory is not { } directory || !DefaultSources(directory, file.FullName, allowCheckoutRoot))
        {
            return Failure($"Choose default C# sources without nested projects or links for '{file.Name}'.");
        }

        var load = sources.Create(directory.FullName, SourceScope.Project, previous: previous);
        if (load.Compilation is not { } compilation)
        {
            return load;
        }

        if (load.Incomplete.Length > 0)
        {
            return Failure(load.Incomplete);
        }

        var assembly = Path.GetFileNameWithoutExtension(file.Name);
        var executable = project.Descendants("OutputType").Any(item => item.Value.Trim() == "Exe");
        var kind = executable ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary;
        var options = compilation.Options.WithOutputKind(kind).WithAllowUnsafe(false);
        // The host's private dependencies are not SDK project references
        var host = compilation.References.Where(item => Path.GetFileName(item.Display) is "EditBear.dll"
            or "Microsoft.CodeAnalysis.dll" or "Microsoft.CodeAnalysis.CSharp.dll" or "Microsoft.CodeAnalysis.VisualBasic.dll");
        compilation = compilation.WithAssemblyName(assembly).WithOptions(options).RemoveReferences(host);
        return new CompilationLoad { Compilation = compilation };
    }

    private static CompilationLoad Compile(
        FileInfo file,
        XElement project,
        SourceCompilation sources,
        MetadataReference? reference = null)
    {
        var load = Prepare(file, project, sources);
        if (load.Compilation is not { } compilation)
        {
            return load;
        }

        if (reference != null)
        {
            compilation = compilation.AddReferences(reference);
        }

        var error = compilation.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error
            || item.Id is "CS0436" or "CS1685");
        if (error != null)
        {
            return Failure($"Cannot verify '{file.Name}'. {error}");
        }

        return new CompilationLoad { Compilation = compilation };
    }

    private static bool DefaultSources(DirectoryInfo directory, string project, bool allowCheckoutRoot = false)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }

            if (entry is DirectoryInfo child)
            {
                if (child.Name is "bin" or "obj" || allowCheckoutRoot && child.Name == ".git")
                {
                    continue;
                }

                var name = child.Name.ToLowerInvariant();
                if (name is ".git" or ".vs" or ".claude" or "node_modules" or "bin" or "obj"
                    || !DefaultSources(child, project))
                {
                    return false;
                }
            }
            else if (entry.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase)
                || entry.Name.EndsWith("proj", StringComparison.OrdinalIgnoreCase) && entry.FullName != project)
            {
                return false;
            }
        }

        return true;
    }

    private static CompilationLoad Failure(string message)
    {
        return new CompilationLoad { Error = message };
    }
}
