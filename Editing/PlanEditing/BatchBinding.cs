using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Editing;

public class BatchBinding
{
    public required CSharpCompilation Compilation { get; set; }
    public bool VerifiedMethods { get; set; }
}
