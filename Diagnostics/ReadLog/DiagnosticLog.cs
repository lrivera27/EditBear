namespace EditBear.Diagnostics;

public class DiagnosticLog
{
    public List<string> Lines { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    public List<string> Errors { get; set; } = [];
    public int? ExitCode { get; set; }
}
