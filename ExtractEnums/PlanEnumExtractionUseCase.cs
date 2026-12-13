using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

internal class PlanEnumExtractionUseCase(
    PlanFileExtractionUseCase planExtraction,
    CSharpEnumExtractor extractor)
{
    public PlannedSourceEdit Execute(ExtractEnumsRequest request)
    {
        var extraction = new FileExtractionRequest
        {
            SourcePath = request.SourcePath,
            Names = request.EnumNames,
            DestinationSubdirectory = "Types",
            DeclarationKind = "enum",
        };
        return planExtraction.Execute(extraction, source => extractor.Plan(source, request.EnumNames));
    }
}
