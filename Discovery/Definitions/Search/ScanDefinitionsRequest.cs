namespace EditBear.Discovery;

public class ScanDefinitionsRequest
    : ICombinedRequest<PrepareDefinitionsResult, DiscoverFilesResult, ScanDefinitionsRequest>
{
    public required IEnumerable<FileInfo> Files { get; set; }
    public required List<string> Names { get; set; }
    public bool CountOnly { get; set; }

    public static ScanDefinitionsRequest From(PrepareDefinitionsResult query, DiscoverFilesResult files)
    {
        return new ScanDefinitionsRequest
        {
            Files = files.Files,
            Names = query.Names,
            CountOnly = query.CountOnly
        };
    }
}
