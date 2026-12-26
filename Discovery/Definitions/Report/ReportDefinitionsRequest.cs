namespace EditBear.Discovery;

public class ReportDefinitionsRequest
{
    public required DefinitionsRequest Query { get; set; }
    public required DefinitionsResult Scan { get; set; }
}
