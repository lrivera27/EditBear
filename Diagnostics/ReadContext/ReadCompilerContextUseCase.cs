using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Diagnostics;

public class ReadCompilerContextUseCase : IUseCase<List<string>, CompilerContext>
{
    private const string LocatedError = @"^(.+\.cs)\((\d+),(\d+)\): error CS\d+:";

    public Result<CompilerContext> Execute(List<string> errors)
    {
        // Prefer the first located C# error over earlier unlocated errors
        var located = errors
            .Select(error => Regex.Match(error, LocatedError))
            .FirstOrDefault(match => match.Success);

        if (located == null)
            return new Result<CompilerContext>.Failure("No located C# error.");

        // Keep the diagnostic if a source location cannot be resolved safely
        var diagnostic = errors.First(error => error.StartsWith(located.Value, StringComparison.Ordinal));
        var partial = new CompilerContext { Diagnostic = diagnostic };

        // Resolve the exact local source path and check both coordinates
        var context = ReadSource(diagnostic, located.Groups);

        if (context == null)
            return new Result<CompilerContext>.Failure("Source context unavailable.", partial);

        return new Result<CompilerContext>.Success(context);
    }

    private CompilerContext? ReadSource(string diagnostic, GroupCollection groups)
    {
        if (!int.TryParse(groups[2].Value, out var line) || !int.TryParse(groups[3].Value, out var column))
            return null;

        string content;

        try
        {
            var path = Resolve(groups[1].Value);

            if (path == null)
                return null;

            content = File.ReadAllText(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A diagnostic remains useful when its source has disappeared
            return null;
        }

        var tree = CSharpSyntaxTree.ParseText(content);
        var lines = tree.GetText().Lines;

        if (line < 1 || line > lines.Count)
            return null;

        if (column < 1 || column > lines[line - 1].Span.Length + 1)
            return null;

        var position = lines[line - 1].Start + column - 1;
        var root = tree.GetRoot();
        var member = FindMember(root, position);
        var first = Math.Max(1, line - 1);
        var last = Math.Min(lines.Count, line + 1);
        var excerpt = new List<string>();

        for (var index = first; index <= last; index++)
        {
            excerpt.Add(lines[index - 1].ToString());
        }

        return new CompilerContext
        {
            Diagnostic = diagnostic,
            Member = member,
            Line = line,
            Column = column,
            Lines = excerpt
        };
    }

    private string? Resolve(string name)
    {
        var root = Environment.CurrentDirectory;
        var path = name.Replace('\\', Path.DirectorySeparatorChar);
        var networkPath = path.StartsWith(@"\\") || path.StartsWith("//");

        if (networkPath)
            return null;

        var parts = path.Split(Path.DirectorySeparatorChar);

        if (parts.Contains(".."))
            return null;

        var relative = Path.GetRelativePath(root, path);

        if (Path.IsPathRooted(relative) || relative.Contains(':'))
            return null;

        var current = root;

        foreach (var part in relative.Split(Path.DirectorySeparatorChar))
        {
            if (part is ".." or ".")
                return null;

            if (!Directory.Exists(current))
                return null;

            var entries = Directory
                .EnumerateFileSystemEntries(current)
                .Where(entry =>
                {
                    var fileName = Path.GetFileName(entry);

                    return string.Equals(fileName, part, StringComparison.OrdinalIgnoreCase);
                })
                .Take(2)
                .ToList();

            if (entries.Count != 1 || Path.GetFileName(entries[0]) != part)
                return null;

            var attributes = File.GetAttributes(entries[0]);

            if (attributes.HasFlag(FileAttributes.ReparsePoint))
                return null;

            current = entries[0];
        }

        return File.Exists(current) ? current : null;
    }

    private string? FindMember(SyntaxNode root, int position)
    {
        var node = root.FindToken(position).Parent;
        var member = node
            ?.AncestorsAndSelf()
            .OfType<MemberDeclarationSyntax>()
            .FirstOrDefault();

        if (member is not BaseMethodDeclarationSyntax method || method.Parent is not TypeDeclarationSyntax owner)
            return null;

        var parameters = method.ParameterList.Parameters.Select(parameter => parameter.Type?.ToString());
        var name = method is MethodDeclarationSyntax declaration ? declaration.Identifier.Text : owner.Identifier.Text;

        return $"{owner.Identifier}.{name}({string.Join(", ", parameters)})";
    }
}
