using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Propagate;

internal class PlanPropertiesUseCase
{
    public PropertyPlan? Execute(PropagateRequest request, out string error)
    {
        var declaration = request.Property.Split('=', 2)[0];
        if (declaration.Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [var type, var name]
            || !PropertyTypes.VisualBasicTypes.ContainsKey(type) || !SyntaxFacts.IsValidIdentifier(name))
        {
            error = "Supply one primitive property such as 'string Title'.";
            return null;
        }

        if (request.Mappings.Count == 0 || request.Mappings.Append(request.Model).Append(request.Dto)
            .Any(path => !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            error = "Supply two C# classes and at least one C# mapping file.";
            return null;
        }

        var model = AddProperty(request.Model, request.Property);
        if (model.Error.Length > 0)
        {
            error = model.Error;
            return null;
        }

        var dto = AddProperty(request.Dto, request.Property);
        if (dto.Error.Length > 0)
        {
            error = dto.Error;
            return null;
        }

        error = string.Empty;
        return new PropertyPlan { Name = name, Model = model, Dto = dto };
    }

    private static PlannedSourceEdit AddProperty(string path, string property)
    {
        return new PlanSourceChangesUseCase().Execute(new EditSourceRequest
        {
            SourcePath = path,
            Changes = [new SourceChange { Operation = EditOperation.Properties, Properties = [property] }],
        });
    }
}
