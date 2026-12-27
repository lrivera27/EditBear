using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Focus.SelectExcerpts;

public class SelectFocusExcerptsUseCaseTests
{
    [Test]
    public void KeepsTheHighestScoringOverlappingExcerpt()
    {
        // Arrange
        var sut = new SelectFocusExcerptsUseCase();
        var best = new FocusExcerpt { Path = "Store.cs", FirstLine = 1, LastLine = 3 };
        var overlap = new FocusExcerpt { Path = "Store.cs", FirstLine = 3, LastLine = 4 };
        var candidates = new FindFocusCandidatesResult
        {
            Implementation =
            [
                new FocusCandidate { Excerpt = overlap, Relevance = 1 },
                new FocusCandidate { Excerpt = best, Relevance = 2 }
            ]
        };

        // Act
        var result = sut.Execute(candidates);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Matches")
            .EqualTo(new List<FocusExcerpt> { best }));
        Assert.That(candidates.Implementation, Has.Count.EqualTo(2));
    }

    [Test]
    public void KeepsTestExamplesWhenTheImplementationBudgetIsFull()
    {
        // Arrange
        var sut = new SelectFocusExcerptsUseCase();
        var full = new FocusExcerpt { Path = "A.cs", Text = new string('a', 4196) };
        var other = new FocusExcerpt { Path = "B.cs", Text = "Read()" };
        var test = new FocusExcerpt { Path = "StoreTests.cs", Text = "Read()" };
        var candidates = new FindFocusCandidatesResult
        {
            Implementation =
            [
                new FocusCandidate { Excerpt = full, Relevance = 2 },
                new FocusCandidate { Excerpt = other, Relevance = 1 }
            ],
            Tests = [new FocusCandidate { Excerpt = test, IsTest = true }]
        };

        // Act
        var result = sut.Execute(candidates);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Matches")
            .EqualTo(new List<FocusExcerpt> { full, test }));
    }
}
