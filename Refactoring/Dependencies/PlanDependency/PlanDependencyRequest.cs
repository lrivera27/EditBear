namespace EditBear.Refactoring;

public class PlanDependencyRequest :
    ICombinedRequest<PlanDependencyConstructorsResult, PlanDependencyCallsResult, PlanDependencyRequest>
{
    public required PlanDependencyConstructorsResult Constructors { get; set; }
    public required PlanDependencyCallsResult Calls { get; set; }

    public static PlanDependencyRequest From(PlanDependencyConstructorsResult constructors, PlanDependencyCallsResult calls)
    {
        return new PlanDependencyRequest { Constructors = constructors, Calls = calls };
    }
}
