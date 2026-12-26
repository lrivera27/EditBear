using EditBear.Editing;

namespace EditBear.Refactoring;

public class PrepareEditStepRequest : ICombinedRequest<EditingPlan, EditingRequest, PrepareEditStepRequest>
{
    public required EditingPlan Plan { get; set; }
    public required EditingRequest Options { get; set; }

    public static PrepareEditStepRequest From(EditingPlan plan, EditingRequest options) =>
        new PrepareEditStepRequest { Plan = plan, Options = options };
}
