namespace EditBear.Refactoring;

public class ThreadCallsResult
{
    public List<ForwardedCall> Calls { get; set; } = [];
    public List<BindingCheck> Checks { get; set; } = [];
}
