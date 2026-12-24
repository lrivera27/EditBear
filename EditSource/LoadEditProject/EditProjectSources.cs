using System.Xml.Linq;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.EditSource;

internal class EditProjectSources
{
    // Keep package and project references local to each caller, even for a shared library
    private readonly Dictionary<string, CSharpCompilation> _libraries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RestoredFramework> _frameworks = new(StringComparer.Ordinal);

    public SourceCompilation Host { get; } = new();

    public CSharpCompilation? CompileLibrary(FileInfo file, XElement settings, RestoredFramework framework)
    {
        var compiler = framework.CreateSources(Host);
        var previous = _libraries.GetValueOrDefault(file.FullName);
        var load = DirectReferenceProject.Prepare(file, settings, compiler, previous: previous);
        if (load.Compilation is not { } candidate)
        {
            return null;
        }

        // The calling project's restore has already been checked. Reuse a library only for identical compiler inputs
        if (previous != null && SameInputs(previous, candidate))
        {
            return previous;
        }

        if (candidate.GetDiagnostics().Any(item => item.Severity == DiagnosticSeverity.Error))
        {
            return null;
        }

        _libraries[file.FullName] = candidate;
        return candidate;
    }

    private static bool SameInputs(CSharpCompilation previous, CSharpCompilation current)
    {
        if (previous.AssemblyName != current.AssemblyName || !previous.Options.Equals(current.Options)
            || !previous.References.SequenceEqual(current.References, ReferenceEqualityComparer.Instance)
            || previous.SyntaxTrees.Length != current.SyntaxTrees.Length)
        {
            return false;
        }

        for (var index = 0; index < previous.SyntaxTrees.Length; index++)
        {
            var before = previous.SyntaxTrees[index];
            var after = current.SyntaxTrees[index];
            if (before == after)
            {
                continue;
            }

            if (before.FilePath != after.FilePath || !before.Options.Equals(after.Options))
            {
                return false;
            }

            var source = before.GetText();
            var candidate = after.GetText();
            if (!source.ContentEquals(candidate))
            {
                return false;
            }
        }

        return true;
    }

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
