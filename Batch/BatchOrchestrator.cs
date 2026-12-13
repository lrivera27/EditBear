using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;

namespace EditBear.Batch;

internal class BatchOrchestrator
{
    public FileEditResult Orchestrate(
        IReadOnlyList<IFileEditRequest> steps,
        bool preview,
        string? batchDirectory = null)
    {
        var requireOrdinaryPaths = steps.Any(step => step is not ExtractEnumsRequest);
        var plans = steps.Select(step => Plan(step, batchDirectory));
        return new ApplyFileEditsUseCase().Execute(plans, preview, requireOrdinaryPaths);
    }

    private static FileEditPlan Plan(IFileEditRequest step, string? batchDirectory)
    {
        string Resolve(string path) => batchDirectory == null ? path : Path.GetFullPath(path, batchDirectory);

        switch (step)
        {
            case EditSourceRequest edit:
                edit.SourcePath = Resolve(edit.SourcePath);
                return new PlanSourceChangesUseCase().Execute(edit);
            case ExtractEnumsRequest enums:
                enums.SourcePath = Resolve(enums.SourcePath);
                return new PlanEnumExtractionUseCase().Execute(enums);
            case ExtractTypesRequest types:
                types.SourcePath = Resolve(types.SourcePath);
                return new PlanTypeExtractionUseCase().Execute(types);
            case CreateClassFilesRequest creation:
                creation.DirectoryPath = Resolve(creation.DirectoryPath);
                return new PlanClassFilesUseCase().Execute(creation);
            default:
                throw new InvalidOperationException($"Unsupported batch request '{step.GetType().Name}'.");
        }
    }
}
