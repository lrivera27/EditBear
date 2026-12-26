namespace EditBear.Tests.Help;

public class CliResult
{
    public required int ExitCode { get; set; }
    public required string Output { get; set; }
    public required string Error { get; set; }
}
