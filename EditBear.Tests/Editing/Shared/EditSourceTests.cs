using NUnit.Framework;

namespace EditBear.Tests.Editing.Shared;

public class EditSourceTests
{
    [TestCase("Empty.cs", "", "\n")]
    [TestCase("Single.vb", "one line", "\n")]
    [TestCase("Windows.cs", "a\r\nb\n", "\r\n")]
    [TestCase("Unix.vb", "a\nb\r\n", "\n")]
    [TestCase("CarriageReturn.cs", "\ra\r\n", "\r")]
    [TestCase("NextLine.vb", "a\u0085b\n", "\u0085")]
    [TestCase("LineSeparator.cs", "\u2028a\r\n", "\u2028")]
    [TestCase("ParagraphSeparator.vb", "a\u2029b", "\u2029")]
    [TestCase("Whitespace.cs", "a\v\f\r\nb", "\r\n")]
    public void FirstSourceLineDeterminesTheInsertedLineEnding(string path, string text, string expected)
    {
        // Arrange
        var sut = EditBear.Editing.EditSource.Parse(path, text);

        // Act
        var ending = sut.Newline;

        // Assert
        Assert.That(ending, Is.EqualTo(expected));
    }
}
