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
        var parseArguments = new ParseRefactoringArgumentsUseCase();
        var load = new LoadRefactoringUseCase(writer, references);
        var report = new ChangeReport();
        var relations = new MemberRelations();

        var editRefactoringOrchestrator = CreateEditing(writer, references);
        var memberOrchestrator = CreateMembers(relations);
        var dependencyOrchestrator = CreateDependencies();
        var propagateOrchestrator = CreatePropagation();

        var resolveMissingType = new ResolveMissingTypeUseCase(input);
        var addUsing = new AddUsingUseCase(relations);
        var addUsingOrchestrator = new AddUsingOrchestrator(resolveMissingType, addUsing);

        var resolveInterface = new ResolveInterfaceSourceUseCase();
        var extractInterface = new ExtractInterfaceUseCase();
        var extractInterfaceOrchestrator = new ExtractInterfaceOrchestrator(resolveInterface, extractInterface);

        var updateCompilation = new UpdateCompilationUseCase();
        var checkBindings = new CheckBindingsUseCase(relations);
        var advanceRefactoringOrchestrator = new AdvanceRefactoringOrchestrator(updateCompilation, checkBindings);

        var errors = new CompilerErrors();
        var checkRefactoring = new CheckRefactoringUseCase(errors);
        var checkFormatting = new CheckFormattingUseCase();
        var checkRefactoringOrchestrator = new CheckRefactoringOrchestrator(checkRefactoring, checkFormatting);
        var applyRefactoring = new ApplyRefactoringUseCase(writer);

        return new RefactoringCommand(
            output,
            error,
            includeSummary,
            parseArguments,
            load,
            editRefactoringOrchestrator,
            memberOrchestrator,
            dependencyOrchestrator,
            propagateOrchestrator,
            addUsingOrchestrator,
            extractInterfaceOrchestrator,
            advanceRefactoringOrchestrator,
            checkRefactoringOrchestrator,
            applyRefactoring,
            report);
    }

    private EditRefactoringOrchestrator CreateEditing(SourceWriter writer, List<string> references)
    {
        var parse = new ParseEditingUseCase();
        var plan = new PlanEditingUseCase(writer, references);
        var summary = new EditSummary();
        var prepare = new PrepareEditStepUseCase(summary);

        return new EditRefactoringOrchestrator(parse, plan, prepare);
    }

    private MemberOrchestrator CreateMembers(MemberRelations relations)
    {
        var parseMembers = new ParseMemberArgumentsUseCase();
        var selectMembers = new SelectMembersUseCase();
        var prepareGroup = new PrepareParameterGroupUseCase(relations);
        var group = new GroupParametersUseCase(relations);
        var resolveParameter = new ResolveThreadParameterUseCase();
        var thread = new ThreadParameterUseCase(relations);
        var rules = new MemberChangeRules();
        var declarations = new MemberDeclarations();
        var arguments = new CallArguments();
        var uses = new MemberUses(relations, arguments);
        var summary = new MemberSummary();
        var change = new ChangeMembersUseCase(relations, rules, declarations, uses, summary);

        return new MemberOrchestrator(
            parseMembers,
            selectMembers,
            prepareGroup,
            group,
            resolveParameter,
            thread,
            change);
    }

    private DependencyOrchestrator CreateDependencies()
    {
        var parse = new ParseDependencyUseCase();
        var targets = new ResolveDependencyTargetsUseCase();
        var resolve = new ResolveDependencyUseCase();
        var constructors = new PlanDependencyConstructorsUseCase();
        var calls = new PlanDependencyCallsUseCase();
        var plan = new PlanDependencyUseCase();
        var examples = new DependencyExamples();
        var readUsage = new ReadTestUsageUseCase();
        var context = new DependencyContextFormatter(examples);
        var prepareReport = new PrepareDependencyReportUseCase(context);
        var describeTests = new DescribeDependencyTestsUseCase();
        var generateFixture = new GenerateFixtureUseCase();
        var complete = new CompleteDependencyUseCase();

        return new DependencyOrchestrator(
            parse,
            targets,
            resolve,
            constructors,
            calls,
            plan,
            readUsage,
            prepareReport,
            describeTests,
            generateFixture,
            complete);
    }

    private PropagateOrchestrator CreatePropagation()
    {
        var layout = new PropagationLayout();
        var expression = new ProjectionExpression();
        var parse = new ParsePropagationUseCase();
        var resolve = new ResolvePropagationUseCase();
        var declare = new DeclarePropertiesUseCase(layout);
        var map = new MapPropertiesUseCase(layout, expression);
        var plan = new PlanPropagationUseCase();

        return new PropagateOrchestrator(parse, resolve, declare, map, plan);
    }
}
