using EditBear.FileEdits;

namespace EditBear.ExtractTypes;

internal class PlanTypeExtractionUseCase
{
    public PlannedSourceEdit Execute(ExtractTypesRequest request)
    {
        var extraction = new FileExtractionRequest
        {
            SourcePath = request.SourcePath,
            Names = request.TypeNames,
            DiscoverNames = request.ExtractAll,
            DeclarationKind = "type",
        };
        var extractor = new CSharpTypeExtractor();
        return new PlanFileExtractionUseCase().Execute(extraction, source => extractor.Plan(source, request));
    }
}
