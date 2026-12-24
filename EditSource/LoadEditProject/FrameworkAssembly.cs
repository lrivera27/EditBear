using System.Reflection;
using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class FrameworkAssembly(AssemblyName identity, MetadataReference reference)
{
    public string FileName => Identity.Name + ".dll";
    public AssemblyName Identity { get; } = identity;
    public MetadataReference Reference { get; } = reference;
}
