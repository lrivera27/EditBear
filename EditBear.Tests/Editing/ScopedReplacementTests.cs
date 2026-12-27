using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ScopedReplacementTests
{
    private const string CSharp = """
        class Store
        {
            int FetchOne(int n = 25) => 25;
            int FetchTwo(int n) { /* 25 */ return n > 25 ? 25 : n; }
            int FetchNone(int n) { var text = "25"; return n + 125; }
            int FetchOther(long n) => 25;
            int History(int n) => 25;
        }
        """;
    private const string UpdatedCSharp = """
        class Store
        {
            int FetchOne(int n = 25) => 100;
            int FetchTwo(int n) { /* 25 */ return n > 100 ? 100 : n; }
            int FetchNone(int n) { var text = "25"; return n + 125; }
            int FetchOther(long n) => 25;
            int History(int n) => 25;
        }
        """;
    private const string Basic = """
        Class Store
            Function FetchOne(n As Integer) As Integer
                Return 25
            End Function
            Function FetchTwo(n As Integer) As Integer
                Return If(n > 25, 25, n) ' 25
            End Function
            Function FetchNone(n As Integer) As Integer
                Dim text As String = "25"
                Return n + 125
            End Function
            Function History(n As Integer) As Integer
                Return 25
            End Function
        End Class
        """;
    private const string UpdatedBasic = """
        Class Store
            Function FetchOne(n As Integer) As Integer
                Return 100
            End Function
            Function FetchTwo(n As Integer) As Integer
                Return If(n > 100, 100, n) ' 25
            End Function
            Function FetchNone(n As Integer) As Integer
                Dim text As String = "25"
                Return n + 125
            End Function
            Function History(n As Integer) As Integer
                Return 25
            End Function
        End Class
        """;
    private const string Selector = "Store.Fetch*(int)";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-scope-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly EditingFactory factory = new();
    private string Source => Path.Combine(folder.FullName, "Store.cs");

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [Test]
    public void PreviewReportsMethodAndReplacementCountsWithoutWriting()
    {
        // Arrange
        File.WriteAllText(Source, CSharp);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, "--in", Selector, "--replace-total", "25", "100", "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("--in=3 'Store.Fetch*(int)' --replace-total=3"));
        Assert.That(output.ToString(), Does.Contain("Would change").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(CSharp));
    }

    [TestCase("Store.cs", Selector, CSharp, UpdatedCSharp)]
    [TestCase("Store.vb", "store.fetch*(integer)", Basic, UpdatedBasic)]
    public void CountsOnlyCodeAcrossMethodsWithDifferentNumbersOfMatches(
        string filename,
        string selector,
        string original,
        string expected)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, filename);
        File.WriteAllText(path, original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", path, "--in=3", selector, "--replace-total=3", "25", "100", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
        Assert.That(output.ToString(), Does.Contain("made 3 replacements. Verified 1 file"));
        Assert.That(output.ToString(), Does.Not.Contain("--replace-total"));
    }

    [TestCase("--in", "--replace-total=3", "Use --in=N")]
    [TestCase("--in=3", "--replace-total", "Use --preview before --replace-total=N.")]
    [TestCase("--in=2", "--replace-total=3", "Expected 2 methods")]
    [TestCase("--in=3", "--replace-total=4", "expected 4 but found 3")]
    [TestCase("--in=3", "--replace", "more than once")]
    public void CountGuardsRejectThePlanBeforeWriting(string scope, string operation, string message)
    {
        // Arrange
        File.WriteAllText(Source, CSharp);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, scope, Selector, operation, "25", "100", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain(message));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(CSharp));
    }

    [TestCase("int Fetch() => 25;", "--in=1 'Fetch*' --replace-total=2")]
    [TestCase("int FetchB() => 25; int FetchC() => 125;", "--in=1,2 'Fetch*' --replace-total=2")]
    public void PreviewCombinesMethodCountsInFileOrder(string members, string expected)
    {
        // Arrange
        var second = Path.Combine(folder.FullName, "Second.cs");
        File.WriteAllText(Source, "class Store { int Fetch() => 25; }");
        File.WriteAllText(second, $"class Second {{ {members} }}");
        var sut = factory.Create(output, error, [], false);

        // Act
        var exit = sut.Run(["edit", Source, second, "--in", "Fetch*", "--replace-total", "25", "100", "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain(expected));
        Assert.That(output.ToString(), Does.Contain("Store.cs").And.Contain("Second.cs"));
    }

    [Test]
    public void DetailedPreviewKeepsTheLocationsAndTotal()
    {
        // Arrange
        File.WriteAllText(Source, CSharp);
        var sut = factory.Create(output, error, [], false);

        // Act
        var exit = sut.Run(["edit", "--details", Source, "--in", Selector, "--replace-total", "25", "100", "--preview"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(output.ToString(), Does.Contain("FetchOne:3 FetchTwo:4 FetchNone:5"));
        Assert.That(output.ToString(), Does.Contain("Change 1 matched 3").And.Contain("--replace-total=3"));
        Assert.That(File.ReadAllText(Source), Is.EqualTo(CSharp));
    }

    [Test]
    public void ExactMethodTotalCountsOnlyItsCodeAcrossUnevenFiles()
    {
        // Arrange
        var second = Path.Combine(folder.FullName, "Second.cs");
        File.WriteAllText(Source, "class Store { int Price() => 25; int Other() => 25; }");
        File.WriteAllText(second, "class Second { int Price() => 25 + 25; }");
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, second, "--in", "Price", "--replace-total=3", "25", "45", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class Store { int Price() => 45; int Other() => 25; }"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("class Second { int Price() => 45 + 45; }"));
        Assert.That(output.ToString(), Does.Contain("made 3 replacements. Verified 2 files"));
    }

    [Test]
    public void UsesTheGroupTotalAcrossFilesAndPreservesTheNextScope()
    {
        // Arrange
        var second = Path.Combine(folder.FullName, "Second.cs");
        File.WriteAllText(Source, "class Store { int Fetch() => 25; int Other() => 25; }");
        File.WriteAllText(second, "class Second { int FetchA() => 25 + 25; int FetchB() => 125; }");
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, second, "--in=1,2", "Fetch*", "--replace-total=3", "25", "100",
            "--next", Source, "--in", "Other", "--replace-total=1", "25", "9", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Source), Is.EqualTo("class Store { int Fetch() => 100; int Other() => 9; }"));
        Assert.That(File.ReadAllText(second), Is.EqualTo("class Second { int FetchA() => 100 + 100; int FetchB() => 125; }"));
        Assert.That(output.ToString(), Does.Contain("made 4 replacements. Verified 2 files"));
    }

    [TestCase("25 /* private */", "5")]
    [TestCase("25 /* private */ + 25", "5")]
    [TestCase("25 /* private */ +", "5 +")]
    public void CannotRemoveCommentsInsideAScopedCodeReplacement(string old, string replacement)
    {
        // Arrange
        var original = "class Store { int Fetch() => 25 /* private */ + 25; }";
        File.WriteAllText(Source, original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, "--in", "Fetch", "--replace-total=1", old, replacement, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(original));
    }

    [TestCase("Item.cs", "class C { string Read() => $\"{25:25}\"; }", "class C { string Read() => $\"{100:25}\"; }")]
    [TestCase("Item.vb", "Class C\n Function Read() As String\n Return $\"{25:25}\"\n End Function\nEnd Class",
        "Class C\n Function Read() As String\n Return $\"{100:25}\"\n End Function\nEnd Class")]
    public void ChangesAnInterpolatedExpressionWithoutChangingItsFormat(string file, string original, string expected)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, file);
        File.WriteAllText(path, original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", path, "--in", "Read", "--replace-total=1", "25", "100", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("Item.cs", "class C {\n /// Old\n int Read() { /* Old */ return 1; }\n}",
        "class C {\n /// New\n int Read() { /* New */ return 1; }\n}")]
    [TestCase("Item.vb", "Class C\n ''' Old\n Function Read() As Integer\n Return 1 ' Old\n End Function\nEnd Class",
        "Class C\n ''' New\n Function Read() As Integer\n Return 1 ' New\n End Function\nEnd Class")]
    public void ScopedCommentsIncludeDocumentationAndBodyComments(string file, string original, string expected)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, file);
        File.WriteAllText(path, original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", path, "--in", "Read", "--replace-comment=2", "Old", "New", "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
    }

    [TestCase("class C { int Read() => 125; }", "No change to this file.")]
    [TestCase("class C { int Read() => 25; }\n#if EXTRA\nclass Extra {}\n#endif", "Cannot safely edit with preprocessor directives.")]
    public void UnsupportedOrEmptyScopesDoNotWrite(string original, string reason)
    {
        // Arrange
        File.WriteAllText(Source, original);
        var sut = factory.Create(output, error, [], true);

        // Act
        var exit = sut.Run(["edit", Source, "--in=1", "Read*", "--replace-total=1", "25", "100", "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain(reason));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Source), Is.EqualTo(original));
    }
}
