namespace EditBear.Help;

public class HelpTopic
{
    public const string EditOptions = """
        Use edit --help OPTION ... for details or edit --help snapshot for build references.
        apply preview diff next each compact details check check-format project-references
        replace replace-total replace-comment comments before after between in body
        rename extract extract-lines add-method property properties add-dependency inject
        """;

    public required string Examples { get; set; }
    public string Details { get; set; } = string.Empty;
}
