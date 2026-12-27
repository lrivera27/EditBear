namespace EditBear.Diagnostics;

public class TestRunResult
{
    public TestCounts? Counts { get; set; }
    public TestOutcome Outcome { get; set; }
    public List<TestFailureDetail> Details { get; set; } = [];
}
