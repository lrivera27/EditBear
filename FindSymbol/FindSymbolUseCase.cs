using System.Runtime.ExceptionServices;
using EditBear.FileEdits;

namespace EditBear.FindSymbol;

internal class FindSymbolUseCase
{
    public IEnumerable<SymbolMatch> Execute(List<string> names, string path, bool excludeTests)
    {
        var root = new DirectoryInfo(path);
        var files = root.Exists ? SourceFiles.Enumerate(root, excludeTests: excludeTests) : [new FileInfo(path)];

        // Limit how much source is held while streaming results in discovery order
        foreach (var batch in files.Chunk(Environment.ProcessorCount))
        {
            var matches = new IEnumerable<SymbolMatch>[batch.Length];
            var failures = SourceFiles.AnalyzeInParallel(batch.Length, index =>
            {
                var file = batch[index];
                var source = SourceFiles.Read(file.FullName);
                var hits = file.Extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
                    ? CSharpMatches.Find(source, names)
                    : VisualBasicMatches.Find(source, names);

                // Parse on the batch workers. A single file can stream directly
                matches[index] = batch.Length == 1 ? hits : hits.ToList();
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
