using Microsoft.CodeAnalysis;

namespace EditBear.EditSource;

internal class RestoredAssembly
{
    public string Name { get; set; } = string.Empty;
    public byte[] Digest { get; set; } = [];
    public MetadataReference? Reference { get; set; }
}
