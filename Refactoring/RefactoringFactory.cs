using EditBear.Editing;
using EditBear.Writing;

namespace EditBear.Refactoring;

public class RefactoringFactory
{
    public RefactoringCommand Create(
        TextReader input,
        TextWriter output,
        TextWriter error,
        List<string> references,
        bool includeSummary,
        SourceWriter writer)
    {
        var parseEditing = new ParseEditingUseCase();
        var planEditing = new PlanEditingUseCase(writer, references);
        var relations = new MemberRelations();
        var load = new LoadRefactoringUseCase(writer);
        var report = new ChangeReport();
        var propagate = new PropagateUseCase();
        var parseDependency = new ParseDependencyUseCase();
        var context = new DependencyContext();
        var fixture = new FixtureTemplate();
        var usage = new TestUsage(fixture);
        var addDependency = new AddDependencyUseCase(context, usage);
        var group = new GroupParametersUseCase(relations);
        var thread = new ThreadParameterUseCase(relations);
        var select = new SelectMembersUseCase();
        var change = new ChangeMembersUseCase(relations);
        var imports = new AddUsingUseCase(input, relations);
        var extract = new ExtractInterfaceUseCase();
        var bindings = new CheckBindingsUseCase(relations);
        var check = new CheckRefactoringUseCase();
        var refactoringOrchestrator = new RefactoringOrchestrator(
            parseEditing,
            planEditing,
            propagate,
            parseDependency,
            addDependency,
            group,
            thread,
            select,
            change,
            imports,
            extract,
            bindings,
            check);
        return new RefactoringCommand(
            output,
            error,
            references,
            includeSummary,
            load,
            refactoringOrchestrator,
            writer,
            report);
    }
}
