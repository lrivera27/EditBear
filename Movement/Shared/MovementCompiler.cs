using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Runtime.InteropServices;

namespace EditBear.Movement;

public class MovementCompiler(List<string> references)
{
    private List<PortableExecutableReference>? metadata;

    public CSharpCompilation Compile(string name, IEnumerable<SyntaxTree> trees, IEnumerable<MetadataReference> dependencies)
    {
        metadata ??= ReadMetadata();
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var all = metadata.Concat(dependencies);

        return CSharpCompilation.Create(name, trees, all, options);
    }

    private List<PortableExecutableReference> ReadMetadata()
    {
        var directory = RuntimeEnvironment.GetRuntimeDirectory();

        return Directory
            .EnumerateFiles(directory, "*.dll")
            .Where(IsFrameworkAssembly)
            .Concat(references)
            .Select(path => MetadataReference.CreateFromFile(path))
            .ToList();
    }

    private bool IsFrameworkAssembly(string path)
    {
        var name = Path.GetFileName(path);

        if (name is "netstandard.dll" or "mscorlib.dll" or "Microsoft.CSharp.dll")
            return true;

        return name.StartsWith("System.") && !path.EndsWith(".Native.dll", StringComparison.OrdinalIgnoreCase);
    }
}
