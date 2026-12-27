using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace EditBear.Tests.Help;

public class CommandReferenceTests
{
    [Test]
    public void LineIndexPointsToEveryCommandAndEditTopicInOrder()
    {
        // Arrange
        var path = ReferencePath();
        var lines = File.ReadAllLines(path);
        var sut = lines
            .TakeWhile(line => !line.StartsWith("##", StringComparison.Ordinal))
            .Where(line => line.StartsWith("  ", StringComparison.Ordinal))
            .Select(line => line.Trim())
            .SelectMany(line => line.Split(" | "))
            .ToList();
        var headings = lines
            .Select((text, index) => new { Text = text, Line = index + 1 })
            .Where(item => item.Text.StartsWith("##", StringComparison.Ordinal))
            .Select(item => $"{item.Line} {Regex.Replace(item.Text, "^## ", "")}")
            .ToList();

        // Act
        var matches = sut.SequenceEqual(headings);

        // Assert
        Assert.That(sut, Is.Not.Empty);
        Assert.That(matches, Is.True, string.Join(" | ", headings));
    }

    private string ReferencePath([CallerFilePath] string file = "")
    {
        var tests = Path.GetDirectoryName(file) ?? string.Empty;

        return Path.Combine(tests, "..", "..", ".agents", "skills", "editbear", "references", "commands.txt");
    }
}
