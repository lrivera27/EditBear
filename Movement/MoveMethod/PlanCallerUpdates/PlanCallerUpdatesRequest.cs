namespace EditBear.Movement;

public class PlanCallerUpdatesRequest : ICombinedRequest<BindCallerProjectResult, SelectMethodsResult, PlanCallerUpdatesRequest>
{
    public required BindCallerProjectResult Project { get; set; }
    public required SelectMethodsResult Selection { get; set; }

    public static PlanCallerUpdatesRequest From(BindCallerProjectResult project, SelectMethodsResult selection) =>
        new PlanCallerUpdatesRequest { Project = project, Selection = selection };
}
