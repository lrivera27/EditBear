namespace EditBear.Writing;

internal class StagedChange
{
    public required string Path { get; init; }
    public required byte[] Planned { get; init; }
    public byte[]? Original { get; init; }
    public string? TemporaryPath { get; set; }
}
