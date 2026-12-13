using EditBear.FileEdits;

namespace EditBear.ExtractTypes;

internal class PlanTypeExtractionUseCase(
    PlanFileExtractionUseCase planExtraction,
    CSharpTypeExtractor extractor)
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
        return planExtraction.Execute(extraction, source => extractor.Plan(source, request));
    }
}
