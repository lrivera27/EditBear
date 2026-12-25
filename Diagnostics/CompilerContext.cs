using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Diagnostics;

public class CompilerContext
{
    private const string LocatedError = @"^(.+\.cs)\((\d+),(\d+)\): error CS\d+:";
    private const int DiagnosticLimit = 240;
    private const int LineLimit = 160;

    public void Append(List<string> errors, List<string> report)
    {
        var located = errors.Select(error => Regex.Match(error, LocatedError)).FirstOrDefault(match => match.Success);
        if (located == null)
        {
            report.AddRange(errors.Take(1));
            return;
        }

        var diagnostic = errors.First(error => error.StartsWith(located.Value, StringComparison.Ordinal));
        report.Add(diagnostic.Length > DiagnosticLimit ? diagnostic[..DiagnosticLimit] + "..." : diagnostic);
        try
        {
            var path = Resolve(located.Groups[1].Value);
            if (path != null && int.TryParse(located.Groups[2].Value, out var line)
                && int.TryParse(located.Groups[3].Value, out var column)
                && AppendSource(path, line, column, report))
            {
                return;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A diagnostic remains useful when its source has disappeared
        }

        report.Add("Source context unavailable.");
    }

    private string? Resolve(string name)
    {
        var root = Environment.CurrentDirectory;
        var path = name.Replace('\\', Path.DirectorySeparatorChar);
        if (path.StartsWith(@"\\") || path.StartsWith("//") || path.Split(Path.DirectorySeparatorChar).Contains(".."))
        {
            return null;
        }

        var relative = Path.GetRelativePath(root, path);
        if (Path.IsPathRooted(relative) || relative.Contains(':'))
        {
            return null;
        }

        var current = root;
        foreach (var part in relative.Split(Path.DirectorySeparatorChar))
        {
            if (part is ".." or "." || !Directory.Exists(current))
            {
                return null;
            }

            var entries = Directory.EnumerateFileSystemEntries(current)
                .Where(entry => string.Equals(Path.GetFileName(entry), part, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToList();
            if (entries.Count != 1 || Path.GetFileName(entries[0]) != part
                || File.GetAttributes(entries[0]).HasFlag(FileAttributes.ReparsePoint))
            {
                return null;
            }

            current = entries[0];
        }

        return File.Exists(current) ? current : null;
    }

    private bool AppendSource(string path, int line, int column, List<string> report)
    {
        var content = File.ReadAllText(path);
        var tree = CSharpSyntaxTree.ParseText(content);
        var lines = tree.GetText().Lines;
        if (line < 1 || line > lines.Count || column < 1 || column > lines[line - 1].Span.Length + 1)
        {
            return false;
        }

        var position = lines[line - 1].Start + column - 1;
        var node = tree.GetRoot().FindToken(position).Parent;
        var member = node?.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault();
        if (member is BaseMethodDeclarationSyntax method && method.Parent is TypeDeclarationSyntax owner)
        {
            var parameters = method.ParameterList.Parameters.Select(parameter => parameter.Type?.ToString());
            var name = method is MethodDeclarationSyntax declaration ? declaration.Identifier.Text : owner.Identifier.Text;
            report.Add($"{owner.Identifier}.{name}({string.Join(", ", parameters)})");
        }

        var first = Math.Max(1, line - 1);
        var last = Math.Min(lines.Count, line + 1);
        for (var index = first; index <= last; index++)
        {
            var text = lines[index - 1].ToString();
            var start = Math.Clamp(column - 1 - LineLimit / 2, 0, Math.Max(0, text.Length - LineLimit));
            var end = Math.Min(text.Length, start + LineLimit);
            var marker = index == line ? ">" : " ";
            report.Add($"{marker}{index} | {text[start..end]}");
        }

        return true;
    }
}
