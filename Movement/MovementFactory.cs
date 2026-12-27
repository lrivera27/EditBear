using EditBear.Writing;

namespace EditBear.Movement;

public class MovementFactory
{
    public MovementCommand Create(bool summary, List<string> references, TextWriter output, TextWriter error)
    {
        var writer = new SourceWriter();
        var paths = new MovementPaths();
        var sources = new MovementSources(writer);
        var compiler = new MovementCompiler(references);
        var report = new ChangeReport();
        var parse = new ParseMovementArgumentsUseCase();
        var parseFileMove = new ParseFileMoveUseCase();
        var planFileMove = new PlanFileMoveUseCase(paths);
        var moveFileOrchestrator = new MoveFileOrchestrator(parseFileMove, planFileMove);
        var planDeletions = new PlanDeletionsUseCase(paths);

        var parseMethods = new ParseMoveMethodUseCase();
        var readClasses = new ReadClassesUseCase(paths, sources);
        var selectMethods = new SelectMethodsUseCase();
        var insertion = new MethodInsertion();
        var planMethods = new PlanMethodMoveUseCase(insertion);
        var bindProject = new BindCallerProjectUseCase(sources, compiler);
        var planUpdates = new PlanCallerUpdatesUseCase(insertion);
        var verifyUpdates = new VerifyCallerUpdatesUseCase();
        var moveMethodOrchestrator = new MoveMethodOrchestrator(
            parseMethods,
            readClasses,
            selectMethods,
            planMethods,
            bindProject,
            planUpdates,
            verifyUpdates);

        var parseType = new ParseMoveTypeUseCase();
        var prepare = new PrepareTypeMoveUseCase(paths);
        var readProjects = new ReadProjectsUseCase(writer, sources);
        var compile = new CompileProjectsUseCase(compiler);
        var resolve = new ResolveTypeMoveUseCase();
        var bindings = new TypeBindings();
        var rewrite = new RewriteTypeSourcesUseCase(bindings);
        var planType = new PlanTypeMoveUseCase();
        var verifyType = new VerifyTypeMoveUseCase(bindings);
        var moveTypeOrchestrator = new MoveTypeOrchestrator(
            parseType,
            prepare,
            readProjects,
            compile,
            resolve,
            rewrite,
            planType,
            verifyType);

        var commit = new CommitMovementUseCase(writer, paths);

        return new MovementCommand(
            summary,
            output,
            error,
            report,
            parse,
            moveFileOrchestrator,
            planDeletions,
            moveMethodOrchestrator,
            moveTypeOrchestrator,
            commit);
    }
}
