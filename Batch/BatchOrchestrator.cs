using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;

namespace EditBear.Batch;

internal class BatchOrchestrator(
    PlanSourceChangesUseCase planChanges,
    PlanEnumExtractionUseCase planEnums,
    PlanTypeExtractionUseCase planTypes,
    PlanClassFilesUseCase planClasses,
    ApplyFileEditsUseCase applyEdits)
{
    public FileEditResult Orchestrate(
        IReadOnlyList<IFileEditRequest> steps,
        bool preview,
        string batchDirectory)
    {
        var requireOrdinaryPaths = steps.Any(step => step is not ExtractEnumsRequest);
        var plans = steps.Select(step => Plan(step, batchDirectory));
        return applyEdits.Execute(plans, preview, requireOrdinaryPaths);
    }

    private FileEditPlan Plan(IFileEditRequest step, string batchDirectory)
    {
        string Resolve(string path) => Path.GetFullPath(path, batchDirectory);

        switch (step)
        {
            case EditSourceRequest edit:
                edit.SourcePath = Resolve(edit.SourcePath);
                return planChanges.Execute(edit);
            case ExtractEnumsRequest enums:
                enums.SourcePath = Resolve(enums.SourcePath);
                return planEnums.Execute(enums);
            case ExtractTypesRequest types:
                types.SourcePath = Resolve(types.SourcePath);
                return planTypes.Execute(types);
            case CreateClassFilesRequest creation:
                creation.DirectoryPath = Resolve(creation.DirectoryPath);
                return planClasses.Execute(creation);
            default:
                var requestType = step.GetType().Name;
                throw new InvalidOperationException($"Unsupported batch request '{requestType}'.");
        }
    }
}
