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
        return new PlanFileExtractionUseCase().Execute(extraction, source =>
        {
            var content = extractor.Plan(source, request.EnumNames);
            return new SourceEditContent
            {
                RemainingSource = content.RemainingSource,
                Sources = content.EnumSources,
                Error = content.Error,
            };
        });
    }
}
