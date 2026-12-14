using System.Text.RegularExpressions;
using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.BuildDiagnostics;

internal class DiagnosticContext
{
    private const int Width = 160;
    private static readonly Regex LocatedError = new(
        @"\A(.+\.cs)\(([0-9]+),([0-9]+)\): error CS[0-9]{4}:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private string? _firstError;
    private Match? _location;

    public void Consider(string error)
    {
        if (_location != null)
        {
            return;
        }

        _firstError ??= error;
        var match = LocatedError.Match(error);
        if (match.Success)
        {
            _firstError = error;
            _location = match;
        }
    }

    public void Print(TextWriter output)
    {
        if (_firstError == null)
        {
            return;
        }

        output.WriteLine(_firstError[..Math.Min(_firstError.Length, 2 * Width)]);
        if (_location == null)
        {
            return;
        }

        try
        {
            var groups = _location.Groups;
            if (int.TryParse(groups[2].Value, out var line) && line > 0
                && int.TryParse(groups[3].Value, out var column) && column > 0
                && LocalSource(groups[1].Value) is { } path)
            {
                var source = SourceFiles.Read(path);
                if (PrintMember(source, line, column, output))
                {
                    return;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // The diagnostic and build status still apply if the source is unavailable
        }

        output.WriteLine("Source context unavailable.");
    }

    private static string? LocalSource(string path)
    {
        // Treat paths from stdin as untrusted. Never search by filename or follow a link
        var local = path.Replace('\\', '/');
        if (local.StartsWith("//", StringComparison.Ordinal) || local.Split('/').Contains("..")
            || Path.IsPathRooted(local) && !Path.IsPathFullyQualified(local))
        {
            return null;
        }

        var directory = new DirectoryInfo(Environment.CurrentDirectory);
        var relative = Path.GetRelativePath(directory.FullName, local);
        if (Path.IsPathRooted(relative) || relative.Contains(':'))
        {
            return null;
        }

        var parts = relative.Split(Path.DirectorySeparatorChar);
        for (var index = 0; index < parts.Length; index++)
        {
            var part = parts[index];
            if (part == ".." || part.Equals(".git", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var matches = directory.EnumerateFileSystemInfos()
                .Where(item => item.Name.Equals(part, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            if (matches is not [var entry] || entry.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || !OperatingSystem.IsWindows() && entry.Name != part)
            {
                return null;
            }

            if (entry is FileInfo file)
            {
                return index == parts.Length - 1 ? file.FullName : null;
            }

            directory = (DirectoryInfo)entry;
            if (SourceFiles.IsCheckoutRoot(directory))
            {
                return null;
            }
        }

        return null;
    }

    private static bool PrintMember(string source, int line, int column, TextWriter output)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var text = tree.GetText();
        var lines = text.Lines;
        if (line > lines.Count || column > lines[line - 1].Span.Length + 1)
        {
            return false;
        }

        var position = lines[line - 1].Start + column - 1;
        var token = tree.GetRoot().FindToken(position);
        var member = token.Parent?.FirstAncestorOrSelf<MemberDeclarationSyntax>();
        if (member?.Parent is not TypeDeclarationSyntax owner || position < member.SpanStart || position > member.Span.End)
        {
            return false;
        }

        var signature = member switch
        {
            MethodDeclarationSyntax method => $"{method.Identifier}{method.TypeParameterList}{CSharpMethod.Signature(method)}",
            ConstructorDeclarationSyntax constructor => $"{constructor.Identifier}{constructor.ParameterList}",
            PropertyDeclarationSyntax property => property.Identifier.Text,
            _ => string.Empty,
        };
        if (signature.Length == 0)
        {
            return false;
        }

        var header = $"{owner.Identifier}.{signature}".ReplaceLineEndings(" ");
        output.WriteLine(header[..Math.Min(header.Length, Width)]);
        for (var index = Math.Max(0, line - 2); index <= Math.Min(lines.Count - 1, line); index++)
        {
            var start = Math.Max(lines[index].Start, member.SpanStart);
            var end = Math.Min(lines[index].End, member.Span.End);
            if (end <= start)
            {
                continue;
            }

            var marker = index == line - 1 ? ">" : " ";
            if (index == line - 1 && end - start > Width)
            {
                start = Math.Clamp(position - Width / 2, start, end - Width);
            }

            var span = new TextSpan(start, Math.Min(Width, end - start));
            output.WriteLine($"{marker}{index + 1} | {text.ToString(span)}");
        }

        return true;
    }
}
