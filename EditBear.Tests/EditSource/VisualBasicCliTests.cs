using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class VisualBasicCliTests
{
    private const string Method = "Public Function Read(id As Integer) As Integer\r\n" +
        "        Return 25 ' End Function\r\n    End Function";
    private const string Source = "Public Class Item\r\n    Private Const Cap As Integer = 25\r\n    " +
        Method + "\r\nEnd Class";
    private string _directory = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-vb-").FullName;
        _path = Path.Combine(_directory, "Item.vb");
        File.WriteAllText(_path, Source);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public async Task Inspect_SuggestsUsableOwnersForMatchingSignatures()
    {
        var other = Source.Replace("Item", "Other").Replace("Return 25", "Return 30");
        File.WriteAllText(_path, Source + "\r\n" + other);

        var error = await TestCli.Run(_directory, ["inspect", "Item.vb", "read(Integer)"], 1);

        Assert.That(error, Does.Contain("Try 'Item.Read(INTEGER)' or 'Other.Read(INTEGER)'"));
        var first = await TestCli.Run(_directory, ["inspect", "Item.vb", "Item.Read(INTEGER)"], 0);
        var second = await TestCli.Run(_directory, ["inspect", "Item.vb", "Other.Read(INTEGER)"], 0);
        Assert.That(first, Does.Contain("Return 25").And.Not.Contain("Return 30"));
        Assert.That(second, Does.Contain("Return 30").And.Not.Contain("Return 25"));
    }

    [Test]
    public async Task Inspect_ListsSpansAndReadsOneMethodIgnoringCase()
    {
        var outline = await TestCli.Run(_directory, ["inspect", "Item.vb"], 0);
        var method = await TestCli.Run(_directory, ["inspect", "Item.vb", "read"], 0);

        Assert.That(outline, Does.Contain("3-5 Public Function Read").And.Not.Contain("Return 25"));
        Assert.That(method.Trim(), Is.EqualTo(Method));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));
    }

    [TestCase("Interface IItem\nClass Other\nEnd Class\nEnd Interface\n", "")]
    [TestCase("Public Interface IItem\n    Function Read(id As Integer) As Integer\nEnd Interface\n", "")]
    [TestCase("", " : Implements IItem")]
    [TestCase("Friend Interface IItem\n    Function Read(id As Integer) As Integer\nEnd Interface\n", ":Implements IItem")]
    public async Task InspectAndScope_OnlySelectTheClassMethod(string prefix, string implements)
    {
        var source = prefix + Source.Replace("Public Class Item", "Public Class Item" + implements);
        File.WriteAllText(_path, source);

        var inspection = await TestCli.Run(_directory, ["inspect", "Item.vb", "Read(Integer)"], 0);
        Assert.That(inspection.Trim(), Is.EqualTo(Method));

        await TestCli.Run(_directory, ["edit", "Item.vb", "--in", "Item.Read(Integer)", "--replace", "25", "42", "--apply"], 0);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(source.Replace("Return 25", "Return 42")));
    }

    [Test]
    public async Task InspectAndScope_KeepAsyncImplementationAndOtherMembersSeparate()
    {
        const string source = """
            Imports System.Threading
            Public Interface IService
                Function RefreshAsync() As Task
            End Interface

            Public Class Service : Implements IService
                Private ReadOnly gate As New SemaphoreSlim(1, 1)

                Async Function RefreshAsync() As Task Implements IService.RefreshAsync
                    Await gate.WaitAsync()
                    Dim path = $"{Guid.NewGuid():N}.tmp"
                    IO.File.Move(path, target, overwrite:=True)
                End Function

                Function Total() As Integer
                    Return values.Sum(Function(x) x.Amount)
                End Function
            End Class
            """;
        File.WriteAllText(_path, source);

        var outline = await TestCli.Run(_directory, ["inspect", "Item.vb"], 0);
        Assert.That(outline, Does.Contain("9-13 Async Function RefreshAsync").And.Not.Contain("Public Interface"));

        var inspection = await TestCli.Run(_directory, ["inspect", "Item.vb", "RefreshAsync()"], 0);
        Assert.That(inspection, Does.Contain("Await gate.WaitAsync()").And.Not.Contain("Function Total"));

        const string oldCode = "overwrite:=True";
        const string newCode = "overwrite:=False";
        await TestCli.Run(_directory, ["edit", "Item.vb", "--in", "RefreshAsync()", "--replace", oldCode, newCode, "--preview"], 0);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));

        await TestCli.Run(_directory, ["edit", "Item.vb", "--in", "RefreshAsync()", "--replace", oldCode, newCode, "--apply"], 0);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(source.Replace(oldCode, newCode)));
    }

    [TestCase("Interface IItem\nEnd Interface\nClass Item")]
    [TestCase("Class Item : Implements IItem")]
    public async Task Insert_RejectsInterfaceLayoutsSupportedOnlyForBodyEdits(string header)
    {
        var source = Source.Replace("Public Class Item", header);
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Item.vb", "--add-method", "Sub Tick()\nEnd Sub", "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [TestCase("\r\n", "\r\n", "\r\n\r\n")]
    [TestCase("\r\n\r\n", "\r\n", "\r\n\r\n")]
    [TestCase("\r\n", "", "\r\n")]
    [TestCase("\r\n", "\r\n    ' Comment on Read\r\n", "\r\n\r\n")]
    [TestCase("\r\n", "    ' Comment on Read\r\n", "\r\n")]
    public async Task AddMethod_FollowsExistingSpacing(string trailing, string gap, string expected)
    {
        var source = Source.Replace("    Public Function Read", gap + "    Public Function Read")
            .Replace("End Function\r\n", "End Function" + trailing);
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Item.vb", "--add-method", "Sub Tick()\nEnd Sub", "--apply"], 0);

        Assert.That(File.ReadAllText(_path), Does.Contain("End Function" + expected + "    Sub Tick()"));
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Edit_ScopesLiteralsAndReindentsMultilineBodies(string mode, bool apply)
    {
        var output = await TestCli.Run(_directory, ["edit", "Item.vb",
            "--body", "read", "Dim value = 25\n\nReturn value", "--in", "Read", "--replace", "25", "42", mode], 0);

        var expected = Source.Replace("Return 25 ' End Function", "Dim value = 42\r\n\r\n        Return value");
        Assert.That(File.ReadAllText(_path), Is.EqualTo(apply ? expected : Source));
        Assert.That(output, Does.Contain(apply ? "Verified" : "Would change"));
    }

    [Test]
    public async Task Edit_AddsPropertiesAndOneSubWithoutChangingExistingMembers()
    {
        await TestCli.Run(_directory, ["edit", "Item.vb", "--properties", "Id As Integer", "Name As String",
            "--add-method", "Public Sub Reset()\n    Id = 0\nEnd Sub", "--apply"], 0);

        var inserted = "    Public Property Id As Integer\r\n    Public Property Name As String\r\n" +
            "    Public Sub Reset()\r\n        Id = 0\r\n    End Sub\r\n";
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source.Replace("End Class", inserted + "End Class")));
    }

    [TestCase("Dim sum = x + y\n        Return SUM * 2", "--rename", "sum", "total", "Dim total = x + y\n        Return total * 2")]
    [TestCase("Return x + y", "--extract", "Combine", "", "Return Combine(x, y)")]
    public async Task NumericRefactoring_UsesOnlyTheChosenFunction(
        string body,
        string operation,
        string argument,
        string name,
        string expected)
    {
        var source = Source.Replace("id As Integer", "x As Integer, y As Integer").Replace("Return 25 ' End Function", body);
        File.WriteAllText(_path, source);
        var arguments = new List<string> { "edit", "Item.vb", "--in", "Read", operation, argument };
        if (name.Length > 0)
        {
            arguments.Add(name);
        }

        await TestCli.Run(_directory, [.. arguments, "--apply"], 0);

        var edited = File.ReadAllText(_path);
        Assert.That(edited, Does.Contain(expected).And.Contain("Cap As Integer = 25"));
        if (operation == "--extract")
        {
            Assert.That(edited, Does.Contain("Private Shared Function Combine(x As Integer, y As Integer) As Integer\r\n        Return x + y"));
        }
    }

    [TestCase("Class", "Private Shared Function")]
    [TestCase("Module", "Private Function")]
    public async Task NumericRefactoring_MovesLocalCalculationsAndPreservesComments(string kind, string modifier)
    {
        var source = $"' Example\nPublic {kind} Item\n    Public Function Cost(x As Integer) As Integer\n" +
            "        Dim fee = x + 1 ' fee\n        Dim sum As Integer = FEE * 3\n" +
            $"        ' fee\n        Return sum + fee\n    End Function\nEnd {kind}";
        File.WriteAllText(_path, source.ReplaceLineEndings("\r"));

        await TestCli.Run(_directory, ["edit", "Item.vb", "--in", "Cost",
            "--rename", "fee", "baseFee", "--extract", "Calculate", "--apply"], 0);

        var result = File.ReadAllText(_path).ReplaceLineEndings("\n");
        Assert.That(result, Does.Contain("Return Calculate(x)").And.Contain(modifier + " Calculate(x As Integer) As Integer"));
        Assert.That(result, Does.Contain("Dim baseFee = x + 1 ' fee").And.Contain("Dim sum As Integer = baseFee * 3"));
        Assert.That(result, Does.Contain("' fee\n        Return sum + baseFee"));
    }

    [TestCase("Dim sum = x + 1\n        Dim SUM = x\n        Return sum", "--rename", "sum", "total")]
    [TestCase("Dim sum = x + 1\n        Dim cost = Other(sum)\n        Return cost", "--extract", "Calculate")]
    [TestCase("Dim sum = later + 1\n        Dim later = x\n        Return sum", "--rename", "sum", "total")]
    [TestCase("Dim sum = x + 1\n        Return NameOf(sum)", "--rename", "sum", "total")]
    [TestCase("Dim sum = x + 1\n        Return sum", "--rename", "sum", "X")]
    [TestCase("Return x + Cap", "--extract", "Combine")]
    [TestCase("Return Other(x)", "--extract", "Combine")]
    public async Task NumericRefactoring_RejectsCallsFieldsAndConflicts(string body, params string[] arguments)
    {
        var source = Source.Replace("id As Integer", "x As Integer").Replace("Return 25 ' End Function", body);
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Item.vb", "--in", "Read", .. arguments, "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [TestCase("--property", "int Rate")]
    [TestCase("--add-method", "Public Function GetFee() As Integer\n    Return 0\nEnd Function")]
    public async Task Insert_RejectsNamesThatWouldShadowExistingReferences(string operation, string value)
    {
        var source = "Class Invoice\n    Inherits Parent\n    Function Due() As Integer\n" +
            "        Return rAtE * 2 + GETFEE()\n    End Function\nEnd Class";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Item.vb", operation, value, "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [Test]
    public async Task Outline_OmitsInitializerAndCommentsWhenTheMethodHasAnEarlyExit()
    {
        var source = Source.Replace("= 25", "= 25 ' note").Replace("Return 25", "If id<10 Then Exit Function");
        File.WriteAllText(_path, source);

        var output = await TestCli.Run(_directory, ["inspect", "Item.vb"], 0);

        Assert.That(output, Does.Contain("Cap As Integer").And.Contain("Function Read").And.Not.Contain("25").And.Not.Contain("note"));
    }

    [TestCase("--add-method", "Public Sub set_Fee()\nEnd Sub")]
    [TestCase("--add-method", "Public Sub get_Fee()\nEnd Sub")]
    public async Task Insert_RejectsGeneratedPropertyAccessors(string operation, string method)
    {
        var source = Source.Replace("Private Const Cap As Integer = 25", "Public Property Fee As Integer");
        File.WriteAllText(_path, source);
        await TestCli.Run(_directory, ["edit", "Item.vb", operation, method, "--apply"], 1);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [TestCase("--property", "Name As End")]
    [TestCase("--property", "Name As String =")]
    [TestCase("--property", "Name As String = Nothing : End Class")]
    [TestCase("--property", "End As String")]
    [TestCase("--property", "cAp As String")]
    [TestCase("--property", "More As Integer : End Class")]
    [TestCase("--add-method", "Public Sub New(id As Integer)\nEnd Sub")]
    [TestCase("--add-method", "Public Sub READ()\nEnd Sub")]
    [TestCase("--add-method", "Public Sub M()\nEnd Sub\nPublic Sub N()\nEnd Sub")]
    public async Task Edit_RejectsMemberCollisionsAndExtraDeclarations(string option, string code)
    {
        await TestCli.Run(_directory, ["edit", "Item.vb", option, code, "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));
    }

    [TestCase("Interface IItem\nClass Item\n" + Method + "\nEnd Class")]
    [TestCase("Class Item : Implements IItem : Public Sub Extra()\nEnd Sub\n" + Method + "\nEnd Class")]
    [TestCase("Class Item : Inherits Other\n" + Method + "\nEnd Class")]
    [TestCase("Class End\n" + Method + "\nEnd Class")]
    [TestCase("Class Item\n" + Method + " : Public Sub Extra()\nEnd Sub\nEnd Class")]
    public async Task Inspect_RejectsReservedClassNamesAndStatementSeparators(string source)
    {
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["inspect", "Item.vb", "Read"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [TestCase("", "\n    Public Sub New(logger As ILogger)\n        Me._logger = logger\n    End Sub\n")]
    [TestCase("    Public Sub New(id As Integer) ' keep\n        Save(id)\n    End Sub\n",
        "    Public Sub New(id As Integer, logger As ILogger) ' keep\n        Me._logger = logger\n        Save(id)\n    End Sub\n")]
    public async Task AddDependency_AddsAFieldAndInitializesItInTheOnlyConstructor(string original, string expected)
    {
        File.WriteAllText(_path, "Class Item\n" + original + "End Class");

        await TestCli.Run(_directory, ["edit", "Item.vb", "--add-dependency", "ILogger", "--apply"], 0);

        Assert.That(File.ReadAllText(_path), Is.EqualTo("Class Item\n    Private ReadOnly _logger As ILogger\n" + expected + "End Class"));
    }

    [TestCase("Sub New(existing As ILOGGER)\nEnd Sub", "ILogger")]
    [TestCase("Shared Sub New()\nEnd Sub", "ILogger")]
    [TestCase("Sub New(Optional id As Integer = 0)\nEnd Sub", "ILogger")]
    [TestCase("Sub New(ParamArray values() As Integer)\nEnd Sub", "ILogger")]
    [TestCase("Sub New()\n    MyBase.New()\nEnd Sub", "ILogger")]
    [TestCase("Sub New()\nEnd Sub\nSub New(id As Integer)\nEnd Sub", "ILogger")]
    [TestCase("Sub New()\n    Dim Logger As Integer\nEnd Sub", "ILogger")]
    [TestCase("Private _LOGGER As ILogger", "ILogger")]
    [TestCase("Public Property Logger As String", "ILogger")]
    [TestCase("", "IEnd")]
    [TestCase("", "ILogger : End Class")]
    public async Task AddDependency_RejectsAmbiguousConstructorsAndUnsafeNames(string members, string type)
    {
        var source = $"Class Item\n{members}\nEnd Class";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Item.vb", "--add-dependency", type, "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [TestCase("Class")]
    [TestCase("Module")]
    public async Task MethodSelection_SharesMultilineOverloadsWithComments(string container)
    {
        var source = $$"""
            Public {{container}} Item
                Public ReadOnly Property Size As Integer
                    Get
                        Return 25
                    End Get
                End Property

                Public Function Read(id As String) As Integer
                    Return 25
                End Function

                ' Selected method
                Public Function Read(
                    ByVal id As Integer,
                    Optional limit As Integer = 25
                ) As Integer ' Keep the header
                    Return id + 25
                End Function
            End {{container}}
            """;
        source = source.ReplaceLineEndings("\r\n");
        File.WriteAllText(_path, source);
        const string selector = "item.read(Integer, Integer)";

        var outline = await TestCli.Run(_directory, ["inspect", "Item.vb"], 0);
        var comments = await TestCli.Run(_directory, ["inspect", "Item.vb", selector, "--comments"], 0);
        var body = await TestCli.Run(_directory, ["inspect", "Item.vb", selector, "--around", "Return id"], 0);

        Assert.That(outline, Does.Contain("2-6 Public ReadOnly Property Size").And.Contain("13-18 Public Function Read"));
        Assert.That(outline, Does.Not.Contain("Return").And.Not.Contain("Keep the header"));
        Assert.That(comments, Does.Contain("Selected method").And.Not.Contain("Return"));
        Assert.That(body, Does.Contain("L13-18").And.Contain("Return id + 25").And.Not.Contain("id As String"));

        await TestCli.Run(_directory, ["edit", "Item.vb", "--in", selector,
            "--replace", "25", "125", "--replace-comment", "Selected method", "Updated method",
            "--replace", "125", "42", "--apply"], 0);

        var expected = source.Replace("Selected method", "Updated method").Replace("id + 25", "id + 42");
        Assert.That(File.ReadAllText(_path), Is.EqualTo(expected));
    }

    [TestCase("Read(\n        id As Integer)", "Read(Integer)")]
    [TestCase("Read(values As Integer(),\n        id As Integer)", "Read(Integer(), Integer)")]
    public async Task Body_PreservesMultilineSignature(string declaration, string selector)
    {
        var source = Source.Replace("Read(id As Integer)", declaration.ReplaceLineEndings("\r\n"));
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Item.vb", "--body", selector, "Return 42", "--apply"], 0);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source.Replace("Return 25 ' End Function", "Return 42")));
    }

    [TestCase("Return \"first\nsecond\"")]
    [TestCase("Return $\"first\nsecond\"")]
    [TestCase("Return <doc>first\nsecond</doc>")]
    public async Task Scope_PreservesMultilineDataWithoutReindentingIt(string replacement)
    {
        var source = Source.Replace(") As Integer", ") As Object");
        File.WriteAllText(_path, source);

        var error = await TestCli.Run(_directory, ["edit", "Item.vb", "--body", "Read", replacement, "--apply"], 1);
        Assert.That(error, Does.Contain("--replace"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));

        await TestCli.Run(_directory, ["edit", "Item.vb", "--in", "Read", "--replace", "Return 25", replacement, "--apply"], 0);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source.Replace("Return 25", replacement.ReplaceLineEndings("\r\n"))));
    }

    [Test]
    public async Task Scope_RejectsNewSyntaxErrors()
    {
        var output = await TestCli.Run(_directory, ["edit", "Item.vb", "--in", "Read", "--replace", "25", "1 + )", "--apply"], 1);

        Assert.That(output, Does.Contain("BC").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));
    }

    [Test]
    public async Task Body_UsesTheOuterTerminatorAfterAMultilineLambda()
    {
        const string body = "Dim f = Function()\n            Return 25\n        End Function\n        Return f()";
        const string other = "    Function Other() As Integer\n        Return 125\n    End Function\n";
        var source = Source.ReplaceLineEndings("\n").Replace("Return 25 ' End Function", body).Replace("End Class", other + "End Class");
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Item.vb", "--body", "Read", "Return 42", "--apply"], 0);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source.Replace(body, "Return 42")));
    }

    [Test]
    public async Task Scope_LeavesXmlAndInterpolatedTextUntouched()
    {
        const string body = "Dim xml = <doc>25</doc>\nDim message = $\"25 {id:D25}\"\nReturn 25";
        var source = Source.Replace("Return 25", body);
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Item.vb", "--in", "Read", "--replace", "25", "42", "--apply"], 0);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source.Replace("Return 25", "Return 42")));
    }

    [TestCase("#If DEBUG Then\n" + Method + "\n#End If")]
    [TestCase(Method + "\n" + "Public Function READ() As Integer\nReturn 1\nEnd Function")]
    [TestCase("Dim s As String = \"abc\n" + Method + "\n\"")]
    [TestCase("Dim xml As XElement = <doc>\n" + Method + "\n</doc>")]
    [TestCase("Public Function Read(\n    id As Integer As Integer\nEnd Function")]
    [TestCase("Public Function Read() As Integer\nDim f = Function()\nReturn 25\nEnd Function")]
    [TestCase("Public Function Read() As Integer\nReturn 25 : End Function\nEnd Function")]
    [TestCase("Public Function Read() As Integer\nEnd Sub")]
    public async Task Body_RejectsAmbiguousOrUnsupportedMethodBoundaries(string members)
    {
        var source = "Class Item\n" + members + "\nEnd Class";
        File.WriteAllText(_path, source);

        await TestCli.Run(_directory, ["edit", "Item.vb", "--body", "Read", "Return 42", "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(source));
    }

    [TestCase("Return 1\nEnd Function\nPublic Function Sneak() As Integer\nReturn 42")]
    [TestCase("Return 1 : End Function")]
    [TestCase("Return \"unclosed")]
    public async Task Scope_RejectsEscapingTheSelectedBody(string code)
    {
        await TestCli.Run(_directory, ["edit", "Item.vb", "--in", "Read", "--replace", "Return 25", code, "--apply"], 1);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(Source));
    }
}
