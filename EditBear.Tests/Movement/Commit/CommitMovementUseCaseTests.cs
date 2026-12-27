using EditBear.Movement;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Movement.Commit;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class CommitMovementUseCaseTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("editbear-commit-");

    [TearDown]
    public void TearDown()
    {
        folder.Delete(recursive: true);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void RejectsChangedOriginalBytesBeforeCreatingCopy(bool preview)
    {
        // Arrange
        var source = Path.Combine(folder.FullName, "A.cs");
        var target = Path.Combine(folder.FullName, "B.cs");
        var expectedError = $"Source changed: '{source}'.";
        var removal = new Removal { Path = source, Original = [0xEF, 0xBB, 0xBF, 65] };
        var plan = new MovementPlan { Removals = [removal], CopyDestination = target };
        var request = new CommitMovementRequest { Plan = plan, Preview = preview };
        File.WriteAllBytes(source, [65]);
        var sut = new CommitMovementUseCase(new SourceWriter(), new MovementPaths());

        // Act
        var outcome = sut.Execute(request);

        // Assert
        Assert.That(outcome, Is.TypeOf<Result<CommitMovementResult>.Failure>());
        Assert.That(outcome, Has
            .Property(nameof(Result<CommitMovementResult>.Failure.Error))
            .EqualTo(expectedError));
        Assert.That(File.ReadAllBytes(source), Is.EqualTo(new byte[] { 65 }));
        Assert.That(File.Exists(target), Is.False);
    }
}
