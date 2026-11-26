namespace EditBear.CreateClasses;

public class CreateClassesRequest
{
    public List<string> ClassNames { get; set; } = [];
    public ClassAccessibility Accessibility { get; set; } = ClassDefinition.DefaultAccessibility;
    public ClassModifier Modifier { get; set; } = ClassDefinition.DefaultModifier;
}
