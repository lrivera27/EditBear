using EditBear.Writing;

namespace EditBear.Setup;

public class SetupFactory
{
    public SetupCommand Create(TextWriter output, TextWriter error, bool summary)
    {
        var writer = new SourceWriter();
        var parseArguments = new ParseSetupArgumentsUseCase();
        var installSkill = new InstallSkillUseCase(writer);
        var setupOrchestrator = new SetupOrchestrator(parseArguments, installSkill);
        var report = new ChangeReport();

        return new SetupCommand(setupOrchestrator, report, output, error, summary);
    }
}
