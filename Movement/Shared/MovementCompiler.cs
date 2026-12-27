using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class MovementCompiler(List<string> references)
{
    private readonly FrameworkReferences platform = new();
    private List<MetadataReference>? metadata;

    public CSharpCompilation Compile(string name, IEnumerable<SyntaxTree> trees, IEnumerable<MetadataReference> dependencies)
    {
        metadata ??= platform.Load(references, coreOnly: true);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var all = metadata.Concat(dependencies);

        return CSharpCompilation.Create(name, trees, all, options);
    }
}
