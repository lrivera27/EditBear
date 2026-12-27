namespace EditBear.Diagnostics;

public class DiagnosticsRequest
{
    public DiagnosticMode Mode { get; set; }
    public int? ExitCode { get; set; }
}
