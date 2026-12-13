using EditBear.FileEdits;

namespace EditBear.ImplementInterface;

internal class ExtractInterfaceOrchestrator
{
    public FileEditResult Orchestrate(string sourcePath, string name, bool preview)
    {
        var plan = new PlanInterfaceExtractionUseCase().Execute(sourcePath, name);
        return new ApplyFileEditsUseCase().Execute([plan], preview);
    }
}
