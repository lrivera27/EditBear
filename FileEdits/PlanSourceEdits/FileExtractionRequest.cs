namespace EditBear.FileEdits;

internal class FileExtractionRequest
{
    public string SourcePath { get; set; } = string.Empty;
    public List<string> Names { get; set; } = [];
    public bool DiscoverNames { get; set; }
    public string DestinationSubdirectory { get; set; } = string.Empty;
    public string DeclarationKind { get; set; } = string.Empty;
}
