using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class PlanEditFilesUseCase(SourceTextEdits textEdits)
{
    public PlannedSourceEdit[] Execute(
        List<EditSourceRequest> requests,
        Dictionary<string, PlannedSourceEdit> plans,
        bool checkFormat)
    {
        // Validate independent VB and loose-file edits alongside all projects in the original request order
        var edits = SourceEditBatch.Plan(requests, request =>
        {
            var edit = plans.TryGetValue(request.SourcePath, out var plan) ? plan : textEdits.Plan(request);
            if (checkFormat && edit.Error.Length == 0)
            {
                edit.Error = ChangedFormatting.Check(edit);
            }

            return edit;
        });
        if (edits.Any(edit => edit.Error.Length > 0))
        {
            return edits;
        }

        var error = ReplacementTotal.Validate(requests);
        return error.Length == 0 ? edits : [new PlannedSourceEdit { Error = error }];
    }
}
