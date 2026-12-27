using System.Reflection;
using NUnit.Framework;

namespace EditBear.Tests.Shared;

public class WorkflowContractTests
{
    [TestCaseSource(nameof(WorkflowTypes))]
    public void ExposesOnlyTheTypedWorkflowOperation(Type sut, Type contract, string suffix, string entry)
    {
        // Arrange
        var name = sut.Name.Split('`')[0];
        var interfaces = sut
            .GetInterfaces()
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == contract)
            .ToList();

        // Act
        var methods = sut.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);

        // Assert
        Assert.That(name, Does.EndWith(suffix));
        Assert.That(interfaces, Has.Count.EqualTo(1), $"Expected one implementation of {contract.Name}");
        Assert.That(methods, Has.Length.EqualTo(1));
        var operation = methods[0];
        var arguments = interfaces[0].GetGenericArguments();
        var request = arguments[0];
        var parameters = operation.GetParameters();
        var response = typeof(Result<>).MakeGenericType(arguments[1]);
        Assert.That(operation.Name, Is.EqualTo(entry));
        Assert.That(operation.IsStatic, Is.False);
        Assert.That(parameters, Has.Length.EqualTo(1));
        Assert.That(parameters[0].ParameterType, Is.EqualTo(request));
        Assert.That(operation.ReturnType, Is.EqualTo(response));
    }

    public static IEnumerable<TestCaseData> WorkflowTypes()
    {
        var types = typeof(IUseCase<,>).Assembly.GetTypes();

        foreach (var type in types)
        {
            if (!type.IsClass)
                continue;

            var name = type.Name.Split('`')[0];

            var contracts = type
                .GetInterfaces()
                .Where(item => item.IsGenericType)
                .Select(item => item.GetGenericTypeDefinition())
                .ToHashSet();

            if (name.EndsWith("UseCase", StringComparison.Ordinal) || contracts.Contains(typeof(IUseCase<,>)))
                yield return new TestCaseData(type, typeof(IUseCase<,>), "UseCase", "Execute");

            if (name.EndsWith("Orchestrator", StringComparison.Ordinal) || contracts.Contains(typeof(IOrchestrator<,>)))
                yield return new TestCaseData(type, typeof(IOrchestrator<,>), "Orchestrator", "Orchestrate");
        }
    }
}
