using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.CreateClasses;

internal class PlanClassFilesUseCase
{
    private static readonly Regex NamespacePattern = new(@"\A[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*\z");

    public PlannedClassFiles Execute(CreateClassFilesRequest request, List<string> declarations)
    {
        if (!IsValidNamespace(request.Namespace))
        {
            return new PlannedClassFiles { Error = $"'{request.Namespace}' is not a supported C# namespace. Use dot-separated ASCII identifiers." };
        }

        return PrepareClassFiles(request, declarations);
    }

    private static bool IsValidNamespace(string name)
    {
        return NamespacePattern.IsMatch(name)
            && name.Split('.').All(part => SyntaxFacts.GetKeywordKind(part) == SyntaxKind.None);
    }

    private static PlannedClassFiles PrepareClassFiles(CreateClassFilesRequest request, List<string> declarations)
    {
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < declarations.Count; index++)
        {
            var fileName = request.Classes[index].Name + ".cs";
            var declaration = declarations[index].ReplaceLineEndings("\n");
            if (!sources.TryAdd(fileName, $"namespace {request.Namespace};\n\n{declaration}\n"))
            {
                var destination = Path.Combine(request.DirectoryPath, fileName);
                return new PlannedClassFiles { Error = $"Multiple class names map to '{destination}'." };
            }
        }

        return ClassFilePaths.Plan(request.DirectoryPath, sources);
    }
}
