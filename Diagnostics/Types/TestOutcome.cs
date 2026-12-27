namespace EditBear.Diagnostics;

public enum TestOutcome
{
    Incomplete,
    Passed,
    Failed,
    Skipped,
    NonzeroExit,
    NoMatches,
    Aborted,
    RunFailed,
    BuildFailed
}
