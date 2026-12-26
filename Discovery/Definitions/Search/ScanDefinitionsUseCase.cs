using System.Buffers;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Discovery;

public class ScanDefinitionsUseCase(SourceDecoder decoder, DefinitionLocationFormatter formatter)
    : IUseCase<DiscoverFilesResult<DefinitionsRequest>, DefinitionsResult>
{
    private const int MaxWorkers = 8;
    private const int FilesPerWorker = 2;

    public Result<DefinitionsResult> Execute(DiscoverFilesResult<DefinitionsRequest> input)
    {
        var request = input.Request;

        // Keep distinct spellings for case-sensitive C# matches
        var names = request.Names
            .Distinct()
            .ToList();

        // Scan C# and VB files in bounded batches
        var scans = ScanSources(input.Files, names, request);

        // Combine matches in source order up to the first failure
        var scan = CombineScans(names, scans);

        if (scan.Error != null)
        {
            // Preserve only earlier locations for the first selector, without a total
            var partial = PartialOutput(request, scan);

            return new Result<DefinitionsResult>.Failure($"Search incomplete. {scan.Error}", partial);
        }

        var result = new DefinitionsResult { Query = request, Matches = scan.Matches };

        return new Result<DefinitionsResult>.Success(result);
    }

    private IEnumerable<DefinitionScan> ScanSources(
        IEnumerable<FileInfo> files,
        List<string> names,
        DefinitionsRequest request)
    {
        var terms = names.ToArray();
        var candidates = SearchValues.Create(terms, StringComparison.OrdinalIgnoreCase);
        var selectors = names.ToLookup(name => name, StringComparer.OrdinalIgnoreCase);
        var workers = Math.Min(Environment.ProcessorCount, MaxWorkers);
        var sources = files.Where(file => file.Extension.ToLowerInvariant() is ".cs" or ".vb");

        DefinitionScan Scan(FileInfo file) => ScanFile(file, candidates, selectors, request.CountOnly);

        foreach (var batch in sources.Chunk(workers * FilesPerWorker))
        {
            var scans = batch.Length == 1
                ? batch.Select(Scan)
                : batch
                    .AsParallel()
                    .AsOrdered()
                    .WithDegreeOfParallelism(workers)
                    .Select(Scan);

            foreach (var scan in scans)
            {
                yield return scan;
            }
        }
    }

    private DefinitionScan CombineScans(List<string> names, IEnumerable<DefinitionScan> scans)
    {
        // Names without declarations still need a zero count
        var result = new DefinitionScan
        {
            Matches = names.ToDictionary(name => name, _ => new DefinitionMatches())
        };

        try
        {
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
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            result.Error = error.Message;
        }

        return result;
    }

    private string? PartialOutput(DefinitionsRequest request, DefinitionScan scan)
    {
        if (request.CountOnly || request.Names.Count == 0)
        {
            return null;
        }

        var locations = scan.Matches[request.Names[0]].Locations;

        if (locations.Count == 0)
        {
            return null;
        }

        var lines = formatter.FormatLocations(locations);

        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private DefinitionScan ScanFile(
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
            return new DefinitionScan { Error = error.Message };
        }

        var source = decoder.DecodeIfSupported(bytes);

        if (source == null)
        {
            return new DefinitionScan { Error = $"Unsupported encoding in '{file.FullName}'." };
        }

        // C# escapes and Unicode formatting characters can change the identifier value
        var containsCandidate = source
            .AsSpan()
            .ContainsAny(candidates);

        if (!containsCandidate && !source.Contains('\\') && Ascii.IsValid(source))
        {
            return new DefinitionScan();
        }

        return FindDeclarations(file, source, names, countOnly);
    }

    private DefinitionScan FindDeclarations(
        FileInfo file,
        string source,
        ILookup<string, string> names,
        bool countOnly)
    {
        var isVB = file.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase);
        var tree = isVB ? VisualBasicSyntaxTree.ParseText(source) : CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var path = countOnly ? string.Empty : Path.GetRelativePath(Environment.CurrentDirectory, file.FullName);
        var result = new DefinitionScan();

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
        var method = node
            .Ancestors()
            .OfType<CS.MethodDeclarationSyntax>()
            .FirstOrDefault();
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
