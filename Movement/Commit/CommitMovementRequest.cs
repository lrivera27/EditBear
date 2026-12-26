namespace EditBear.Movement;

public class CommitMovementRequest
{
    public required MovementPlan Plan { get; set; }
    public bool Preview { get; set; }
}
