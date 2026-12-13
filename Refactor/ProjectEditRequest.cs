using EditBear.EditSource;

namespace EditBear.Refactor;

internal class ProjectEditRequest : IRefactorStep
{
    public List<EditSourceGroup> Groups { get; set; } = [];
}
