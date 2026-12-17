using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Propagate;

internal class PlanPropertyMappingsUseCase(PlanSourceEditUseCase planSourceEdit)
{
    public PropertyMappingPlan Execute(PropertyPlan properties, PropagateRequest request)
    {
        var projection = CreateProjection(properties, request.Transforms);
        if (projection == null)
        {
            return new PropertyMappingPlan { ProjectionError = "Choose distinct non-generic classes in the same namespace without inheritance." };
        }

        var edits = request.Mappings.Select(path => planSourceEdit.Execute(path, projection.Add)).ToList();
        if (edits.All(edit => edit.Error.Length == 0) && projection.UnusedTransform is { } target)
        {
            return new PropertyMappingPlan { ProjectionError = $"No new property mapped to '{target}'. Use --set Target.Property expression." };
        }

        return new PropertyMappingPlan { Edits = edits };
    }

    private static PropertyProjection? CreateProjection(
        PropertyPlan properties,
        Dictionary<string, string> transforms)
    {
        var model = ReadClass(properties.Model);
        var dto = ReadClass(properties.Dto);
        if (model == null || dto == null || model.Identifier.ValueText == dto.Identifier.ValueText)
        {
            return null;
        }

        var scope = PropertyProjection.NamespaceOf(model);
        if (scope != PropertyProjection.NamespaceOf(dto))
        {
            return null;
        }

        return new PropertyProjection(model.Identifier.Text, dto.Identifier.Text, scope, properties.Names, transforms);
    }

    private static ClassDeclarationSyntax? ReadClass(PlannedSourceEdit plan)
    {
        var root = CSharpSyntaxTree.ParseText(plan.Content.RemainingSource).GetCompilationUnitRoot();
        var members = root.Members is [BaseNamespaceDeclarationSyntax scope] ? scope.Members : root.Members;
        return members is [ClassDeclarationSyntax { TypeParameterList: null, BaseList: null } model] ? model : null;
    }
}
