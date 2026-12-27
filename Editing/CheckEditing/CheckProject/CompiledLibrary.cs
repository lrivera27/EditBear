using Microsoft.CodeAnalysis;

namespace EditBear.Editing;

public class CompiledLibrary
{
    public required CompilationReference Current { get; set; }
    public required CompilationReference Original { get; set; }
}
