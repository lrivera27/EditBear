using EditBear.FileEdits;

namespace EditBear.ExtractEnums;

internal class PlanEnumExtractionUseCase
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
        var extractor = new CSharpEnumExtractor();
        return new PlanFileExtractionUseCase().Execute(extraction, source => extractor.Plan(source, request.EnumNames));
    }
}
