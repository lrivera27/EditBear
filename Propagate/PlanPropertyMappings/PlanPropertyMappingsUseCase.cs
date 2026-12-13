using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Propagate;

internal class PlanPropertyMappingsUseCase
{
    public PropertyMappingPlan Execute(PropertyPlan properties, List<string> paths)
    {
        var projection = CreateProjection(properties);
        if (projection == null)
        {
            return new PropertyMappingPlan { ProjectionError = "Choose distinct non-generic classes in the same namespace without inheritance." };
        }

        var planner = new PlanSourceEditUseCase();
        var edits = paths.Select(path => planner.Execute(path, projection.Add)).ToList();
        return new PropertyMappingPlan { Edits = edits };
    }

    private static PropertyProjection? CreateProjection(PropertyPlan properties)
    {
        var model = ReadClass(properties.Model);
        var dto = ReadClass(properties.Dto);
        if (model == null || dto == null || model.Identifier.ValueText == dto.Identifier.ValueText
            || PropertyProjection.NamespaceOf(model) != PropertyProjection.NamespaceOf(dto))
        {
            return null;
        }

        return new PropertyProjection(
            model.Identifier.Text,
            dto.Identifier.Text,
            PropertyProjection.NamespaceOf(model),
            properties.Name);
    }

    private static ClassDeclarationSyntax? ReadClass(PlannedSourceEdit plan)
    {
        var root = CSharpSyntaxTree.ParseText(plan.Content.RemainingSource).GetCompilationUnitRoot();
        var members = root.Members is [BaseNamespaceDeclarationSyntax scope] ? scope.Members : root.Members;
        return members is [ClassDeclarationSyntax { TypeParameterList: null, BaseList: null } model] ? model : null;
    }
}
