namespace EditBear.CreateClasses;

public class ClassDefinition
{
    public const ClassAccessibility DefaultAccessibility = ClassAccessibility.Public;
    public const ClassModifier DefaultModifier = ClassModifier.None;

    public string Name { get; set; } = string.Empty;
    public ClassAccessibility Accessibility { get; set; } = DefaultAccessibility;
    public ClassModifier Modifier { get; set; } = DefaultModifier;
}
