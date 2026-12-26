namespace EditBear.Setup;

public class ParseSetupArgumentsUseCase : IUseCase<List<string>, InstallSkillRequest>
{
    public Result<InstallSkillRequest> Execute(List<string> arguments)
    {
        // The project folder is optional but the final mode is required
        if (arguments is not (["setup", "--preview" or "--apply"] or ["setup", _, "--preview" or "--apply"]))
            return new Result<InstallSkillRequest>.Failure("Use setup [folder] --preview or setup [folder] --apply.");

        var directory = arguments.Count == 3 ? arguments[1] : ".";

        if (directory.StartsWith("--", StringComparison.Ordinal))
            return new Result<InstallSkillRequest>.Failure($"Expected an existing project folder, got '{directory}'.");

        var request = new InstallSkillRequest
        {
            Directory = directory,
            Preview = arguments[^1] == "--preview"
        };

        return new Result<InstallSkillRequest>.Success(request);
    }
}
