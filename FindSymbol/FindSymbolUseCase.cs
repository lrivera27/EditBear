using EditBear.FileEdits;

namespace EditBear.FindSymbol;

internal class FindSymbolUseCase
{
    public IEnumerable<SymbolMatch> Execute(string name, string path)
    {
        var root = new DirectoryInfo(path);
        var files = root.Exists ? SourceFiles.Enumerate(root) : [new FileInfo(path)];
        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(Environment.CurrentDirectory, file.FullName);
            var source = SourceFiles.Read(file.FullName);
            var matches = file.Extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
                ? CSharpMatches.Find(source, name)
                : VisualBasicMatches.Find(source, name);
            foreach (var match in matches)
            {
                match.Path = relative;
                yield return match;
            }
        }
    }

}
