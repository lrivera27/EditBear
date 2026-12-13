using System.Runtime.ExceptionServices;
using EditBear.FileEdits;

namespace EditBear.FindSymbol;

internal class FindSymbolUseCase
{
    public IEnumerable<SymbolMatch> Execute(string name, string path)
    {
        var root = new DirectoryInfo(path);
        var files = root.Exists ? SourceFiles.Enumerate(root) : [new FileInfo(path)];

        // Limit how much source is held while streaming results in discovery order
        foreach (var batch in files.Chunk(Environment.ProcessorCount))
        {
            var matches = new IEnumerable<SymbolMatch>[batch.Length];
            var failures = SourceFiles.AnalyzeInParallel(batch.Length, index =>
            {
                var file = batch[index];
                var source = SourceFiles.Read(file.FullName);
                matches[index] = file.Extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
                    ? CSharpMatches.Find(source, name)
                    : VisualBasicMatches.Find(source, name);
            });

            for (var index = 0; index < batch.Length; index++)
            {
                if (failures[index] is { } failure)
                {
                    ExceptionDispatchInfo.Throw(failure);
                }

                var relative = Path.GetRelativePath(Environment.CurrentDirectory, batch[index].FullName);
                foreach (var match in matches[index])
                {
                    match.Path = relative;
                    yield return match;
                }
            }
        }
    }

}
