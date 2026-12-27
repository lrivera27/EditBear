namespace EditBear.Setup;

public class SetupOrchestrator(
    ParseSetupArgumentsUseCase parseArguments,
    InstallSkillUseCase installSkill) : IOrchestrator<List<string>, InstallSkillResult>
{
    public Result<InstallSkillResult> Orchestrate(List<string> arguments)
    {
        // Select the project folder and require an explicit write mode
        var request = parseArguments.Execute(arguments);

        // Preserve an existing skill or prepare the requested installation
        return installSkill.Execute(request);
    }
}
