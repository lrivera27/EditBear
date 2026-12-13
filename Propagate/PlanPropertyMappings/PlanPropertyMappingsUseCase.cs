using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Propagate;

internal class PlanPropertyMappingsUseCase
{
    public List<PlannedSourceEdit> Execute(PropertyPlan properties, List<string> paths, out string error)
    {
        var model = ReadClass(properties.Model);
        var dto = ReadClass(properties.Dto);
        if (model == null || dto == null || model.Identifier.ValueText == dto.Identifier.ValueText
            || PropertyProjection.NamespaceOf(model) != PropertyProjection.NamespaceOf(dto))
        {
            error = "Choose distinct non-generic classes in the same namespace without inheritance.";
            return [];
        }

        var projection = new PropertyProjection(
            model.Identifier.Text,
            dto.Identifier.Text,
            PropertyProjection.NamespaceOf(model),
            properties.Name);
        var planner = new PlanSourceEditUseCase();
        error = string.Empty;
        return paths.Select(path => planner.Execute(path, projection.Add)).ToList();
    }

    private static ClassDeclarationSyntax? ReadClass(PlannedSourceEdit plan)
    {
        var root = CSharpSyntaxTree.ParseText(plan.Content.RemainingSource).GetCompilationUnitRoot();
        var members = root.Members is [BaseNamespaceDeclarationSyntax scope] ? scope.Members : root.Members;
        return members is [ClassDeclarationSyntax { TypeParameterList: null, BaseList: null } model] ? model : null;
    }
}
