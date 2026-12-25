using System.Buffers;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Discovery;

public class ScanDefinitionsUseCase(SourceDecoder decoder)
{
    private const int MaxWorkers = 8;

    public DefinitionsResult Execute(IEnumerable<FileInfo> files, DefinitionsRequest request)
    {
        var names = request.Names.Distinct().ToList();
        var terms = names.ToArray();
        var candidates = SearchValues.Create(terms, StringComparison.OrdinalIgnoreCase);
        var selectors = names.ToLookup(name => name, StringComparer.OrdinalIgnoreCase);
        var result = new DefinitionsResult();
        foreach (var name in names)
        {
            result.Matches[name] = new DefinitionMatches();
        }

        var workers = Math.Min(Environment.ProcessorCount, MaxWorkers);
        var sources = files.Where(file => file.Extension.ToLowerInvariant() is ".cs" or ".vb");
        try
        {
            foreach (var batch in sources.Chunk(workers * 2))
            {
                DefinitionsResult Scan(FileInfo file) => ScanFile(file, candidates, selectors, request.CountOnly);
                var scans = batch.Length == 1
                    ? batch.Select(Scan)
                    : batch.AsParallel().AsOrdered().WithDegreeOfParallelism(workers).Select(Scan);
                foreach (var scan in scans)
                {
                    if (scan.Error != null)
                    {
                        result.Error = scan.Error;
                        return result;
                    }

                    foreach (var matches in scan.Matches)
                    {
                        var combined = result.Matches[matches.Key];
                        combined.Count += matches.Value.Count;
                        combined.Locations.AddRange(matches.Value.Locations);
                    }
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            result.Error = error.Message;
        }

        return result;
    }

    private DefinitionsResult ScanFile(
        FileInfo file,
        SearchValues<string> candidates,
        ILookup<string, string> names,
        bool countOnly)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(file.FullName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new DefinitionsResult { Error = error.Message };
        }

        var source = decoder.DecodeIfSupported(bytes);
        if (source == null)
        {
            return new DefinitionsResult { Error = $"Unsupported encoding in '{file.FullName}'." };
        }

        // C# escapes and Unicode formatting characters can change the identifier value
        if (!source.AsSpan().ContainsAny(candidates) && !source.Contains('\\') && Ascii.IsValid(source))
        {
            return new DefinitionsResult();
        }

        return FindDeclarations(file, source, names, countOnly);
    }

    private DefinitionsResult FindDeclarations(
        FileInfo file,
        string source,
        ILookup<string, string> names,
        bool countOnly)
    {
        var isVB = file.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase);
        var tree = isVB ? VisualBasicSyntaxTree.ParseText(source) : CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var path = countOnly ? string.Empty : Path.GetRelativePath(Environment.CurrentDirectory, file.FullName);
        var result = new DefinitionsResult();
        foreach (var node in root.DescendantNodes())
        {
            var identifier = DeclarationName(node);
            if (identifier.IsMissing || identifier.RawKind == 0 || !names.Contains(identifier.ValueText))
            {
                continue;
            }

            var location = countOnly ? null : GetLocation(path, node, identifier);
            foreach (var name in names[identifier.ValueText])
            {
                if (!isVB && name != identifier.ValueText)
                {
                    continue;
                }

                if (!result.Matches.TryGetValue(name, out var matches))
                {
                    matches = new DefinitionMatches();
                    result.Matches[name] = matches;
                }

                matches.Count++;
                if (location != null)
                {
                    matches.Locations.Add(location);
                }
            }
        }

        return result;
    }

    private DefinitionLocation GetLocation(string path, SyntaxNode node, SyntaxToken identifier)
    {
        var method = node.Ancestors().OfType<CS.MethodDeclarationSyntax>().FirstOrDefault();
        var position = node.SyntaxTree.GetLineSpan(identifier.Span);
        return new DefinitionLocation
        {
            Path = path,
            Line = position.StartLinePosition.Line + 1,
            Method = method?.Identifier.ValueText,
        };
    }

    private SyntaxToken DeclarationName(SyntaxNode node)
    {
        return node switch
        {
            CS.BaseTypeDeclarationSyntax type => type.Identifier,
            CS.MethodDeclarationSyntax method => method.Identifier,
            CS.ConstructorDeclarationSyntax constructor => constructor.Identifier,
            CS.EnumMemberDeclarationSyntax member => member.Identifier,
            CS.PropertyDeclarationSyntax property => property.Identifier,
            CS.EventDeclarationSyntax @event => @event.Identifier,
            CS.DelegateDeclarationSyntax declaration => declaration.Identifier,
            CS.VariableDeclaratorSyntax variable => variable.Identifier,
            CS.LocalFunctionStatementSyntax local => local.Identifier,
            CS.SingleVariableDesignationSyntax designation => designation.Identifier,
            CS.ParameterSyntax parameter => parameter.Identifier,
            CS.TypeParameterSyntax parameter => parameter.Identifier,
            VB.TypeStatementSyntax type => type.Identifier,
            VB.MethodStatementSyntax method => method.Identifier,
            VB.DeclareStatementSyntax external => external.Identifier,
            VB.SubNewStatementSyntax constructor => constructor.NewKeyword,
            VB.EnumStatementSyntax enumeration => enumeration.Identifier,
            VB.EnumMemberDeclarationSyntax member => member.Identifier,
            VB.PropertyStatementSyntax property => property.Identifier,
            VB.EventStatementSyntax @event => @event.Identifier,
            VB.DelegateStatementSyntax declaration => declaration.Identifier,
            VB.ModifiedIdentifierSyntax variable => variable.Identifier,
            VB.TypeParameterSyntax parameter => parameter.Identifier,
            _ => default,
        };
    }
}
