using System.Reflection;
using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery;

public class DiscoveryContractTests
{
    [TestCaseSource(nameof(WorkflowTypes))]
    public void ExposesOnlyTheTypedWorkflowOperation(Type sut, Type contract, string entry)
    {
        // Arrange
        var interfaces = sut
            .GetInterfaces()
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == contract)
            .ToList();

        // Act
        var methods = sut.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);

        // Assert
        Assert.That(interfaces, Has.Count.EqualTo(1), $"Expected one implementation of {contract.Name}");
        Assert.That(methods, Has.Length.EqualTo(1));
        var operation = methods[0];
        var arguments = interfaces[0].GetGenericArguments();
        var parameters = operation.GetParameters();
        var response = typeof(Result<>).MakeGenericType(arguments[1]);
        Assert.That(operation.Name, Is.EqualTo(entry));
        Assert.That(operation.IsStatic, Is.False);
        Assert.That(parameters, Has.Length.EqualTo(1));
        Assert.That(parameters[0].ParameterType, Is.EqualTo(arguments[0]));
        Assert.That(operation.ReturnType, Is.EqualTo(response));
    }

    public static IEnumerable<TestCaseData> WorkflowTypes()
    {
        var types = typeof(DiscoveryCommand).Assembly.GetTypes();

        foreach (var type in types)
        {
            if (!type.IsClass || type.Namespace is not { } feature)
            {
                continue;
            }

            if (feature != "EditBear.Discovery" && !feature.StartsWith("EditBear.Discovery.", StringComparison.Ordinal))
            {
                continue;
            }

            var name = type.Name.Split('`')[0];

            if (name.EndsWith("UseCase", StringComparison.Ordinal))
            {
                yield return new TestCaseData(type, typeof(IUseCase<,>), "Execute");
            }

            if (name.EndsWith("Orchestrator", StringComparison.Ordinal))
            {
                yield return new TestCaseData(type, typeof(IOrchestrator<,>), "Orchestrate");
            }
        }
    }
}
