using System.Buffers;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Discovery;

public class ScanDefinitionsUseCase(SourceDecoder decoder)
    : IUseCase<ScanDefinitionsRequest, ScanDefinitionsResult>
{
    private const int MaxWorkers = 8;
    private const int FilesPerWorker = 2;

    public Result<ScanDefinitionsResult> Execute(ScanDefinitionsRequest request)
    {
        if (request.Names.Count == 0)
            return new Result<ScanDefinitionsResult>.Failure("Expected at least one declaration name.");

        // Scan each spelling once even when files and names are supplied directly
        var names = request.Names
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Scan C# and VB files in bounded batches
        var scans = ScanSources(request, names);

        // Combine matches in source order up to the first failure
        return CombineScans(names, scans, request.CountOnly);
    }

    private IEnumerable<Result<ScanDefinitionsResult>> ScanSources(ScanDefinitionsRequest request, List<string> names)
    {
        var terms = names.ToArray();
        var candidates = SearchValues.Create(terms, StringComparison.OrdinalIgnoreCase);
        var selectors = names.ToLookup(name => name, StringComparer.OrdinalIgnoreCase);
        var workers = Math.Min(Environment.ProcessorCount, MaxWorkers);
        var sources = request.Files.Where(file => file.FullName.HasSourceFileExtension());

        // Workers only read this empty result. Each file with declarations owns its matches
        var empty = new ScanDefinitionsResult { Matches = [] };
        var noMatches = new Result<ScanDefinitionsResult>.Success(empty);

        Result<ScanDefinitionsResult> Scan(FileInfo file) => ScanFile(file, candidates, selectors, request.CountOnly, noMatches);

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

    private Result<ScanDefinitionsResult> CombineScans(
        List<string> names,
        IEnumerable<Result<ScanDefinitionsResult>> scans,
        bool countOnly)
    {
        // Names without declarations still need a zero count
        var result = new ScanDefinitionsResult
        {
            Matches = names.ToDictionary(name => name, _ => new DefinitionMatches())
        };

        try
        {
            foreach (var scan in scans)
            {
                if (scan is not Result<ScanDefinitionsResult>.Success { Value: var file })
                {
                    var failure = scan.PropagateFailure<ScanDefinitionsResult>();

                    return new Result<ScanDefinitionsResult>.Failure(failure.Error, result);
                }

                foreach (var matches in file.Matches)
                {
                    var combined = result.Matches[matches.Key];
                    combined.Count += matches.Value.Count;

                    if (!countOnly)
                        combined.Locations.AddRange(matches.Value.Locations);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new Result<ScanDefinitionsResult>.Failure(error.Message, result);
        }

        return new Result<ScanDefinitionsResult>.Success(result);
    }

    private Result<ScanDefinitionsResult> ScanFile(
        FileInfo file,
        SearchValues<string> candidates,
        ILookup<string, string> names,
        bool countOnly,
        Result<ScanDefinitionsResult>.Success noMatches)
    {
        byte[] bytes;

        try
        {
            bytes = File.ReadAllBytes(file.FullName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return new Result<ScanDefinitionsResult>.Failure(error.Message);
        }

        var source = decoder.DecodeIfSupported(bytes);

        if (source == null)
            return new Result<ScanDefinitionsResult>.Failure($"Unsupported encoding in '{file.FullName}'.");

        // C# escapes and Unicode formatting characters can change the identifier value
        var containsCandidate = source
            .AsSpan()
            .ContainsAny(candidates);

        var needsSyntax = containsCandidate || source.Contains('\\') || !Ascii.IsValid(source);

        if (!needsSyntax)
            return noMatches;

        var result = FindDeclarations(file, source, names, countOnly);

        return result == null ? noMatches : new Result<ScanDefinitionsResult>.Success(result);
    }

    private ScanDefinitionsResult? FindDeclarations(
        FileInfo file,
        string source,
        ILookup<string, string> names,
        bool countOnly)
    {
        var isVB = file.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase);
        var tree = isVB ? VisualBasicSyntaxTree.ParseText(source) : CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var path = countOnly ? string.Empty : Path.GetRelativePath(Environment.CurrentDirectory, file.FullName);
        Dictionary<string, DefinitionMatches>? byName = null;

        foreach (var node in root.DescendantNodes())
        {
            var identifier = DeclarationName(node);

            if (identifier.IsMissing || identifier.RawKind == 0 || !names.Contains(identifier.ValueText))
                continue;

            var location = countOnly ? null : GetLocation(path, node, identifier);

            foreach (var name in names[identifier.ValueText])
            {
                if (!isVB && name != identifier.ValueText)
                    continue;

                byName ??= [];

                if (!byName.TryGetValue(name, out var matches))
                {
                    matches = new DefinitionMatches();
                    byName[name] = matches;
                }

                matches.Count++;

                if (location != null)
                    matches.Locations.Add(location);
            }
        }

        return byName == null ? null : new ScanDefinitionsResult { Matches = byName };
    }

    private SourceMatch GetLocation(string path, SyntaxNode node, SyntaxToken identifier)
    {
        var method = node
            .Ancestors()
            .OfType<CS.MethodDeclarationSyntax>()
            .FirstOrDefault();
        var position = node.SyntaxTree.GetLineSpan(identifier.Span);

        return new SourceMatch
        {
            Kind = "Definition",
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
