using EditBear.Refactor;

namespace EditBear.EditSource;

internal class ProjectEditRequest : IRefactorStep
{
    public List<EditSourceGroup> Groups { get; set; } = [];
}
