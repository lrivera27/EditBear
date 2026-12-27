namespace EditBear.Help;

public class ResolveEditHelpUseCase(EditHelp editHelp) : IUseCase<List<string>, string>
{
    public Result<string> Execute(List<string> options)
    {
        // Validate each requested option before returning any text
        var sections = new List<string>();

        foreach (var option in options)
        {
            var topic = editHelp.Resolve(option);

            if (topic == null)
                return new Result<string>.Failure($"Unknown edit operation '{option}'. {HelpTopic.EditOptions}");

            var section = string.Join(Environment.NewLine, topic.Examples, topic.Details);
            sections.Add(section);
        }

        // Collapse aliases that describe the same edit
        var distinct = sections.Distinct();
        var text = string.Join(Environment.NewLine, distinct);

        return new Result<string>.Success(text);
    }
}
