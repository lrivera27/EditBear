namespace EditBear.Refactoring;

public class CheckBindingsRequest :
    ICombinedRequest<UpdateCompilationResult, AdvanceRefactoringRequest, CheckBindingsRequest>
{
    public required UpdateCompilationResult Update { get; set; }
    public required List<BindingCheck> Checks { get; set; }

    public static CheckBindingsRequest From(UpdateCompilationResult update, AdvanceRefactoringRequest request)
    {
        return new CheckBindingsRequest { Update = update, Checks = request.Step.Checks };
    }
}
