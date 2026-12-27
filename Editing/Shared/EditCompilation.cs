using EditBear.Writing;
using Microsoft.CodeAnalysis;

namespace EditBear.Editing;

public class EditCompilation
{
    private readonly FrameworkReferences platform = new();

    public List<MetadataReference> Resolve(List<SourceChange> files, ProjectLibraries inputs)
    {
        if (inputs.IncludesFramework)
            return platform.ReadFiles(inputs.Libraries);

        // A proposed edit cannot grant its own project a new compiler dependency
        var compiler = files.Any(file => platform.UsesCompiler(file.Original));

        return platform.Load(inputs.Libraries, includeCompiler: compiler, framework: inputs.Framework);
    }
}
