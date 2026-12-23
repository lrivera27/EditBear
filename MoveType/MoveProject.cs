using System.Xml;
using System.Xml.Linq;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.MoveType;

internal class MoveProject(FileInfo file, XElement xml, byte[] original, CSharpCompilation compilation)
{
    private readonly Dictionary<MoveProject, XElement> _includes = [];
    private readonly HashSet<MoveProject> _closure = [];

    public string DirectoryPath { get; } = file.DirectoryName ?? string.Empty;
    public string PathName { get; } = file.FullName;
    public CSharpCompilation Compilation { get; set; } = compilation;
    public HashSet<MoveProject> References { get; } = [];
    public bool UsesMovedType { get; set; }
    public bool NeedsSource { get; set; }

    public static string Load(List<string> paths, List<MoveProject> projects)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sources = new SourceCompilation();
        foreach (var path in paths)
        {
            var file = DirectReferenceProject.LocalProject(path, Environment.CurrentDirectory);
            if (file == null || !names.Add(file.Name))
            {
                return $"Choose distinct local .csproj files without links or inherited build settings. Check '{path}'.";
            }

            var bytes = File.ReadAllBytes(file.FullName);
            var xml = DirectReferenceProject.Read(file, allowTestProperties: true);
            if (xml == null || xml.Elements("ItemGroup").Any(group => group.HasAttributes)
                || !FileContent.Matches(file.FullName, bytes))
            {
                return $"Choose a simple net10.0 SDK project. Check '{path}'.";
            }

            var load = DirectReferenceProject.Prepare(file, xml, sources);
            if (load.Compilation == null)
            {
                return load.Error;
            }

            projects.Add(new MoveProject(file, xml, bytes, load.Compilation));
        }

        foreach (var project in projects)
        {
            var error = project.ReadReferences(projects);
            if (error.Length > 0)
            {
                return error;
            }
        }

        return Compile(projects);
    }

    private string ReadReferences(List<MoveProject> projects)
    {
        foreach (var item in xml.Elements("ItemGroup").Elements())
        {
            if (item.Name != "ProjectReference" || !item.IsEmpty
                || item.Attributes().ToList() is not [var include] || include.Name != "Include")
            {
                return $"Use only unconditional <ProjectReference Include=\"...\" /> items in '{file.Name}'.";
            }

            var dependency = DirectReferenceProject.LocalProject(include.Value, DirectoryPath);
            var project = projects.Find(candidate => PathsEqual(candidate.PathName, dependency?.FullName));
            if (project == null || !References.Add(project))
            {
                return $"Missing or duplicate project in --projects for '{include.Value}' in '{file.Name}'.";
            }

            _includes.Add(project, item);
        }

        return string.Empty;
    }

    public static bool PathsEqual(string path, string? other)
    {
        return path.Equals(other, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    public bool Owns(string path)
    {
        var relative = Path.GetRelativePath(DirectoryPath, path);
        return !Path.IsPathRooted(relative) && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    public static string Compile(List<MoveProject> projects)
    {
        var pending = projects.ToList();
        while (pending.Count > 0)
        {
            var project = pending.Find(candidate => !candidate.References.Any(pending.Contains));
            if (project == null)
            {
                return "ProjectReference cycle in the move scope.";
            }

            // SDK project references are transitive. Rebuild every edge against the current sources
            pending.Remove(project);
            project._closure.Clear();
            foreach (var dependency in project.References)
            {
                project._closure.Add(dependency);
                project._closure.UnionWith(dependency._closure);
            }

            var previous = project.Compilation.References.OfType<CompilationReference>();
            var current = project._closure.Select(item => item.Compilation.ToMetadataReference());
            project.Compilation = project.Compilation.RemoveReferences(previous).AddReferences(current);
            var error = project.Compilation.GetDiagnostics().FirstOrDefault(item =>
                item.Severity == DiagnosticSeverity.Error || item.Id is "CS0436" or "CS1685");
            if (error != null)
            {
                return $"Cannot verify '{project.PathName}'. {error}";
            }
        }

        return string.Empty;
    }

    public PlannedSourceEdit? PlanReferences(List<MoveProject> projects)
    {
        var added = References.Except(_includes.Keys).ToList();
        var removed = _includes.Keys.Except(References).ToList();
        if (added.Count == 0 && removed.Count == 0)
        {
            return null;
        }

        // Edit only the affected items, preserving the project's original XML and trivia
        var source = FileContent.Decode(original);
        var text = SourceText.From(source);
        var changes = new List<TextChange>();
        foreach (var project in removed)
        {
            var item = _includes[project];
            var start = Start(item);
            var end = source.IndexOf("/>", start, StringComparison.Ordinal) + 2;
            var span = TextSpan.FromBounds(start, end);
            var replacement = added.Count == 0 ? string.Empty : Include(added[0]);
            changes.Add(new TextChange(span, replacement));
            if (added.Count != 0)
            {
                added.RemoveAt(0);
            }
        }

        if (added.Count > 0)
        {
            var newline = FileContent.GetLineBreak(source);
            var entries = string.Join(newline + "    ", added.Select(Include));
            var group = $"<ItemGroup>{newline}    {entries}{newline}  </ItemGroup>{newline}  ";
            var first = xml.Elements().First();
            var insert = new TextSpan(Start(first), 0);
            changes.Add(new TextChange(insert, group));
        }

        var updated = text.WithChanges(changes).ToString();
        var rendered = XElement.Parse(updated);
        var check = new MoveProject(file, rendered, original, Compilation);
        var error = check.ReadReferences(projects);
        if (error.Length > 0 || !check.References.SetEquals(References))
        {
            return new PlannedSourceEdit { Error = $"Cannot verify project references in {PathName}." };
        }

        return Replacement(PathName, original, updated);

        int Start(IXmlLineInfo element)
        {
            return text.Lines[element.LineNumber - 1].Start + element.LinePosition - 2;
        }

        string Include(MoveProject project)
        {
            var relative = Path.GetRelativePath(DirectoryPath, project.PathName).Replace('\\', '/');
            var attribute = new XAttribute("Include", relative);
            return new XElement("ProjectReference", attribute).ToString();
        }
    }

    public static PlannedSourceEdit Replacement(string path, byte[] bytes, string text)
    {
        return new PlannedSourceEdit
        {
            SourcePath = path,
            PreviewPaths = [path],
            OriginalBytes = bytes,
            Encoding = FileContent.GetSourceEncoding(bytes),
            Content = new SourceEditContent { RemainingSource = text },
            Error = SourceFiles.ValidateWritableSource(path),
        };
    }
}
