namespace EditBear.Movement;

public class PlanTypeMoveResult
{
    public List<MovementProject> Projects { get; set; } = [];
    public Dictionary<string, List<string>> ExpectedBindings { get; set; } = new(SourcePaths.Comparer);
    public required MovementPlan Plan { get; set; }
}
