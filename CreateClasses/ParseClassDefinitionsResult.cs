namespace EditBear.CreateClasses;

public class ParseClassDefinitionsResult
{
    public List<ClassDefinition> Definitions { get; set; } = [];
    public string Error { get; set; } = string.Empty;
}
