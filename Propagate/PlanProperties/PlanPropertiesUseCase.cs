using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Propagate;

internal class PlanPropertiesUseCase(PlanSourceChangesUseCase planChanges)
{
    public PropertyPlan Execute(PropagateRequest request)
    {
        var names = new List<string>();
        foreach (var declaration in request.Properties)
        {
            var property = CSharpMembers.ReadProperty(declaration);
            if (!request.CheckProject && property?.Type is not PredefinedTypeSyntax)
            {
                return new PropertyPlan { Error = "Supply one primitive property such as 'string Title', or use --properties." };
            }

            if (property == null || property.Identifier.Text != property.Identifier.ValueText)
            {
                return new PropertyPlan { Error = "Supply each property as 'Type Name' or 'Type Name = expression' without escaped names." };
            }

            names.Add(property.Identifier.Text);
        }

        if (!HasCSharpTargets(request))
        {
            return new PropertyPlan { Error = "Supply two C# classes and at least one C# mapping file." };
        }

        var model = AddProperties(request.Model, request.Properties);
        if (model.Error.Length > 0)
        {
            return new PropertyPlan { Error = model.Error };
        }

        var dto = AddProperties(request.Dto, request.Properties);
        if (dto.Error.Length > 0)
        {
            return new PropertyPlan { Error = dto.Error };
        }

        return new PropertyPlan { Names = names, Model = model, Dto = dto };
    }

    private static bool HasCSharpTargets(PropagateRequest request)
    {
        return request.Mappings.Count > 0 && request.Mappings.Append(request.Model).Append(request.Dto)
            .All(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase));
    }

    private PlannedSourceEdit AddProperties(string path, List<string> properties)
    {
        var change = new SourceChange { Operation = EditOperation.Properties, Properties = properties };
        var request = new EditSourceRequest { SourcePath = path, Changes = [change] };
        return planChanges.Execute(request);
    }
}
