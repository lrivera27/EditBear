using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;

namespace EditBear.Discovery.Inspect;

public class ReadInspectionSourceUseCase : IUseCase<InspectionRequest, ReadInspectionSourceResult>
{
    public Result<ReadInspectionSourceResult> Execute(InspectionRequest request)
    {
        SourceText source;

        try
        {
            // Decode the requested file before attempting syntax analysis
            var bytes = File.ReadAllBytes(request.Path);
            source = DecodeSource(bytes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new Result<ReadInspectionSourceResult>.Failure(error.Message);
        }

        // A file-wide excerpt can still be useful when the source has syntax errors
        if (request.IsFileExcerpt)
        {
            var textOnly = new ReadInspectionSourceResult { Text = source };

            return new Result<ReadInspectionSourceResult>.Success(textOnly);
        }

        // Parse the document once in its source language
        var basic = request.Path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var tree = basic ? VisualBasicSyntaxTree.ParseText(source) : CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();

        // Reject unsupported syntax before selecting members
        var syntaxError = ValidateSyntax(root, basic);

        if (syntaxError != null)
            return new Result<ReadInspectionSourceResult>.Failure(syntaxError);

        var document = new ReadInspectionSourceResult { Text = source, Root = root };

        return new Result<ReadInspectionSourceResult>.Success(document);
    }

    private SourceText DecodeSource(byte[] bytes)
    {
        Encoding encoding = bytes switch
        {
            [0xff, 0xfe, ..] => new UnicodeEncoding(false, true, true),
            [0xfe, 0xff, ..] => new UnicodeEncoding(true, true, true),
            _ => new UTF8Encoding(false, true)
        };
        var content = encoding
            .GetString(bytes)
            .TrimStart('\uFEFF');

        return SourceText.From(content);
    }

    private string? ValidateSyntax(SyntaxNode root, bool basic)
    {
        var hasErrors = root
            .GetDiagnostics()
            .Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        if (hasErrors)
            return "Invalid source syntax.";

        var hasUnsupportedSeparator = basic && root
            .DescendantTrivia()
            .Any(IsUnsupportedSeparator);

        if (hasUnsupportedSeparator)
            return "Unsupported VB statement separator.";

        return null;
    }

    private bool IsUnsupportedSeparator(SyntaxTrivia trivia)
    {
        if (trivia.RawKind != (int)Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.ColonTrivia)
            return false;

        var nextToken = trivia.Token.GetNextToken();

        return !nextToken.Text.Equals("Implements", StringComparison.OrdinalIgnoreCase);
    }
}
