namespace EditBear.Tests.Diagnostics;

internal class FailingReader(Exception failure) : TextReader
{
    public override string? ReadLine() => throw failure;
}
