namespace EditBear.Movement;

public class PlanTypeMoveRequest
    : ICombinedRequest<Dictionary<MovementProject, List<RewrittenSource>>, ResolveTypeMoveResult, PlanTypeMoveRequest>
{
    public required Dictionary<MovementProject, List<RewrittenSource>> Sources { get; set; }
    public required MovementProject Origin { get; set; }
    public required MovementProject Destination { get; set; }
    public required Removal Removal { get; set; }

    public static PlanTypeMoveRequest From(Dictionary<MovementProject, List<RewrittenSource>> sources, ResolveTypeMoveResult move) =>
        new PlanTypeMoveRequest
        {
            Sources = sources,
            Origin = move.Origin,
            Destination = move.Destination,
            Removal = move.Removal
        };
}
