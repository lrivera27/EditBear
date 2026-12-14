using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.Refactor.AddDependency;

[TestFixture]
public class AddDependencyTests
{
    private const string Service = "namespace App; class Service { public Service(int id) { Save(id); } void Save(int id) {} }";
    private const string Factory = "namespace App; class Factory { Service Create(IClock clock) => new Service(1 /* id */); }";
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-dependency-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string Write(string name, string text)
    {
        var file = Path.Combine(_directory, name);
        File.WriteAllText(file, text, Encoding.Unicode);
        return file;
    }

    [TestCase("1", "IClock clock, int id, int count", "source, 1, 2", "clock: source, count: 2, id: 1")]
    [TestCase("2", "int id, IClock clock, int count", "1, source, 2", "count: 2, clock: source, id: 1")]
    public async Task AddDependency_InsertsAtTheSelectedPositionAndPreservesNamedBindings(
        string position,
        string parameters,
        string positional,
        string named)
    {
        const string source = "class Service\n{\n    public Service(int id, int count) { }\n}";
        const string caller = "class Factory { Service A(IClock source) => new Service(1, 2); "
            + "Service B(IClock source) => new(count: 2, id: 1); }";
        Write("IClock.cs", "interface IClock {}");
        var service = Write("Service.cs", source);
        var factory = Write("Factory.cs", caller);
        string[] command = ["add-dependency", "Service", "IClock", "--argument", "source", "--position", position];

        await TestCli.Run(_directory, [.. command, "--preview"], 0);
        Assert.That(File.ReadAllText(service), Is.EqualTo(source));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(caller));

        await TestCli.Run(_directory, [.. command, "--apply"], 0);
        var expected = $"class Service\n{{\n    private readonly IClock _clock;\n    public Service({parameters}) {{ _clock = clock; }}\n}}";
        Assert.That(File.ReadAllText(service), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(caller.Replace("count: 2, id: 1", named).Replace("(1, 2)", $"({positional})")));
    }

    [TestCase("1", "IClock clock, int id", "clock, 1 /* id */")]
    [TestCase(null, "int id, IClock clock", "1, clock /* id */")]
    public async Task AddDependency_DocumentsTheParameterAndUpdatesTheCallerInOneApply(
        string? position,
        string parameters,
        string arguments)
    {
        const string id = "    /// <param name=\"id\">Job number.</param>\r\n";
        const string clock = "    /// <param name=\"clock\">A &amp; B &lt;UTC&gt; &quot;now&quot; &lt;/param&gt;</param>\r\n";
        const string source = "namespace App; class Service\r\n{\r\n" + id + "    public Service(int id) { }\r\n}";
        Write("IClock.cs", "namespace App; interface IClock {}");
        var service = Write("Service.cs", source);
        var factory = Write("Factory.cs", Factory);
        var command = new List<string> { "add-dependency", "Service", "IClock", "--argument", "clock" };
        if (position != null)
        {
            command.AddRange(["--position", position]);
        }

        var output = await TestCli.Run(_directory, [.. command, "--param-doc", "A & B <UTC> \"now\" </param>", "--apply"], 0);
        var documentation = position == null ? id + clock : clock + id;
        var expected = "namespace App; class Service\r\n{\r\n    private readonly IClock _clock;\r\n"
            + documentation + $"    public Service({parameters}) {{ _clock = clock; }}\r\n}}";
        Assert.That(output, Does.Contain("Verified 2 written files"));
        Assert.That(File.ReadAllBytes(service), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(expected))));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(Factory.Replace("1 /* id */", arguments)));
    }

    [TestCase("", "Clock")]
    [TestCase("/// <summary>Job</summary>", "Clock")]
    [TestCase("/// <param name=\"other\">Other</param>", "Clock")]
    [TestCase("/// <param name=\"id\">ID</param>", " ")]
    [TestCase("/// <param name=\"id\">ID</param>", "Clock\nextra")]
    [TestCase("/// <param name=\"id\">ID</param>", "Clock\u0001")]
    public async Task AddDependency_RejectsUnsupportedParameterDocsBeforeWriting(string docs, string text)
    {
        Write("IClock.cs", "namespace App; interface IClock {}");
        var service = Write("Service.cs", $"namespace App; class Service\n{{\n    {docs}\n    public Service(int id) {{ }}\n}}");
        var factory = Write("Factory.cs", Factory);
        var before = File.ReadAllBytes(service);
        var caller = File.ReadAllBytes(factory);
        var output = await TestCli.Run(_directory,
            ["inject", "Service", "IClock", "--argument", "clock", "--param-doc", text, "--position", "1", "--apply"], 1);

        Assert.That(output, Does.Contain("param").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(service), Is.EqualTo(before));
        Assert.That(File.ReadAllBytes(factory), Is.EqualTo(caller));
    }

    [TestCase("0", "public Service(int id) {}", Factory)]
    [TestCase("3", "public Service(int id) {}", Factory)]
    [TestCase("1", "public Service(int id) {} public Service() {}", Factory)]
    [TestCase("1", "public Service(int id) {}", "namespace App; class Other { Service Bad() => new Service(1); }")]
    [TestCase("1", "public Service(int id) {}", "namespace App; class Other { Service Bad(IClock clock, dynamic n) => new Service(n); }")]
    [TestCase("1", "/// <param name=\"id\">Missing end\n    public Service(int id) {}", Factory)]
    [TestCase("1", "/// <param name=\"other\">Other</param>\n    public Service(int id) {}", Factory)]
    [TestCase("1", "/// <param name=\"id\">A</param>\n    /// <param name=\"id\">B</param>\n    public Service(int id) {}", Factory)]
    public async Task AddDependency_InvalidPositionConstructorDocumentationOrCallerLeavesAllBytesIntact(
        string position,
        string members,
        string caller)
    {
        Write("IClock.cs", "namespace App; interface IClock {}");
        var service = Write("Service.cs", $"namespace App; class Service\n{{\n    {members}\n}}");
        var factory = Write("Factory.cs", caller);
        var beforeService = File.ReadAllBytes(service);
        var beforeFactory = File.ReadAllBytes(factory);

        var error = await TestCli.Run(_directory,
            ["add-dependency", "Service", "IClock", "--argument", "clock", "--position", position, "--apply"], 1);

        Assert.That(error, Is.Not.Empty.And.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(service), Is.EqualTo(beforeService));
        Assert.That(File.ReadAllBytes(factory), Is.EqualTo(beforeFactory));
    }

    [TestCase("add-dependency", "--preview", false)]
    [TestCase("add-dependency", "--apply", true)]
    [TestCase("inject", "--apply", true)]
    public async Task AddDependency_UpdatesConstructorAndTypedCallersTogether(string command, string mode, bool apply)
    {
        Write("IClock.cs", "namespace App; interface IClock { }");
        var service = Write("Service.cs", Service);
        var factory = Write("Factory.cs", Factory);
        var other = Write("Other.cs", "namespace App; class Other { readonly Service _service; Other(IClock clock) { _service = new Service(2); } } // new Service(2)");
        var output = await TestCli.Run(_directory, [command, "Service", "IClock", "--argument", "clock", mode], 0);

        Assert.That(output, Does.Contain("constructors: 1, call sites: 2"));
        Assert.That(output.Contains("Verified 3 written files"), Is.EqualTo(apply));
        var updated = Service.Replace("public Service(int id) {", "private readonly IClock _clock; public Service(int id, IClock clock) { _clock = clock;");
        Assert.That(File.ReadAllText(service), Is.EqualTo(apply ? updated : Service));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(apply ? Factory.Replace("1 /*", "1, clock /*") : Factory));
        Assert.That(File.ReadAllBytes(factory).AsSpan().StartsWith(Encoding.Unicode.GetPreamble()), Is.True);
        Assert.That(File.ReadAllText(other), Does.EndWith(apply ? "(2, clock); } } // new Service(2)" : "(2); } } // new Service(2)"));
    }

    [Test]
    public async Task AddDependency_CreatesConstructorAndUpdatesTwoFactoriesInItsFile()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "App"));
        Write("App/IClock.cs", "interface IClock { }");
        var service = Write("App/Service.cs", "class Service\r\n{\r\n    static Service Create(IClock source, bool flag) => flag ? new Service() : new Service();\r\n}");
        Write("Outside.cs", "class Service {}");

        var output = await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", "source", "--root", "App", "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 1 written file"));
        Assert.That(File.ReadAllText(service), Does.Contain("flag ? new Service(source) : new Service(source);")
            .And.Contain("public Service(IClock clock)\r\n    {\r\n        _clock = clock;"));
    }

    [TestCase("partial class Service { public Service(int id) {} }")]
    [TestCase("class Service { public Service(int id) {} public Service() {} }")]
    [TestCase("class Service { IClock _clock; public Service(int id) {} }")]
    [TestCase("class Service { public Service(int id = 0) {} }")]
    public async Task AddDependency_DoesNotChangeEarlierCallersWhenConstructorPlanningFails(string declaration)
    {
        Write("IClock.cs", "namespace App; interface IClock { }");
        var factory = Write("Factory.cs", Factory);
        var service = Write("Service.cs", "namespace App; " + declaration);

        await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", "clock", "--apply"], 1);

        Assert.That(File.ReadAllText(factory), Is.EqualTo(Factory));
        Assert.That(File.ReadAllText(service), Is.EqualTo("namespace App; " + declaration));
    }

    [TestCase("class Other { Service Run() => new Service(1); }")]
    [TestCase("class Other { Service Run(object clock) => new Service(1); }")]
    [TestCase("class Other { Service Run(IClock clock) => new Service(); }")]
    [TestCase("class Other { Service Run<IClock>(IClock clock) => new Service(1); }")]
    [TestCase("class Other : Service { Other() : base(1) {} }")]
    [TestCase("using S = App.Service; class Other { S Run() => new S(1); }")]
    [TestCase("static class IClock {}")]
    [TestCase("interface IClock<T> {}")]
    [TestCase("file interface IClock {}")]
    [TestCase("namespace Nested { interface IClock {} }")]
    [TestCase("class Service {}")]
    [TestCase("Return New SERVICE(1)", "Other.vb")]
    public async Task AddDependency_RefusesUnresolvedReferencesBeforeAnyWrite(string extra, string name = "Other.cs")
    {
        if (!extra.Contains("interface IClock") && !extra.Contains("class IClock"))
        {
            Write("IClock.cs", "namespace App; interface IClock { }");
        }

        var service = Write("Service.cs", Service);
        var factory = Write("Factory.cs", Factory);
        var other = Write(name, "namespace App; " + extra);

        await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", "clock", "--apply"], 1);

        Assert.That(File.ReadAllText(service), Is.EqualTo(Service));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(Factory));
        Assert.That(File.ReadAllText(other), Is.EqualTo("namespace App; " + extra));
    }

    [TestCase("Service Run(IClock clock) => new(1);", "new(1, clock)")]
    [TestCase("Service Run(IClock clock) => new Service(id: 1);", "new Service(id: 1, clock: clock)")]
    [TestCase("object Run(IClock clock) => new App.Service(1);", "new App.Service(1, clock)")]
    [TestCase("object Run(IClock clock) => () => new Service(1);", "() => new Service(1, clock)")]
    [TestCase("object Run(IClock source) { var clock = source; return new Alias(1); }", "new Alias(1, clock)")]
    public async Task AddDependency_ResolvesOtherNamespacesAndInferredCreations(string method, string expected)
    {
        Write("Service.cs", Service);
        Write("IClock.cs", "namespace App; interface IClock { }");
        var caller = Write("Factory.cs", $"using App; using Alias = App.Service; namespace Front; class Factory {{ {method} }}");

        await TestCli.Run(_directory, ["add-dependency", "App.Service", "IClock", "--argument", "clock", "--apply"], 0);

        Assert.That(File.ReadAllText(caller), Does.Contain(expected));
    }

    [Test]
    public async Task AddDependency_ForwardsOneReadablePropertyAtEachBoundConstruction()
    {
        Write("IClock.cs", "namespace App; interface IClock {} class Holder<T>(T value) { public T Object => value; }");
        var service = Write("Service.cs", Service);
        const string source = "namespace App; class Factory { readonly Holder<IClock> source; "
            + "Factory(Holder<IClock> source) { this.source = source; First = new Service(1); } "
            + "Service First; Service Second() => new(id: 2); }";
        var factory = Write("Factory.cs", source);
        string[] command = ["add-dependency", "Service", "IClock", "--argument", "source.Object", "--position", "1"];

        await TestCli.Run(_directory, [.. command, "--preview"], 0);
        Assert.That(File.ReadAllText(service), Is.EqualTo(Service));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(source));

        var output = await TestCli.Run(_directory, [.. command, "--apply"], 0);
        Assert.That(output, Does.Contain("call sites: 2").And.Contain("Verified 2 written files"));
        Assert.That(File.ReadAllText(service), Does.Contain("Service(IClock clock, int id) { _clock = clock;"));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(source.Replace("new Service(1)", "new Service(source.Object, 1)")
            .Replace("new(id: 2)", "new(clock: source.Object, id: 2)")));
    }

    [TestCase("public object Clock { get; }")]
    [TestCase("public IClock Clock { private get; set; }")]
    [TestCase("public static IClock Clock { get; }")]
    [TestCase("public dynamic Clock { get; }")]
    [TestCase("public IClock Clock;")]
    [TestCase("public IClock Clock() => null;", "context.Clock()")]
    [TestCase("public Context Inner { get; }", "context.Inner.Clock")]
    public async Task AddDependency_RefusesUnsupportedPropertyArgumentsBeforeWriting(string member, string argument = "context.Clock")
    {
        Write("IClock.cs", "namespace App; interface IClock {} class Context { public IClock Clock { get; } }");
        var service = Write("Service.cs", Service);
        var factory = Write("Factory.cs", $"namespace App; class Other {{ {member} }} class Factory {{ "
            + "Service A(Context context) => new(1); Service B(Other context) => new(2); }");
        var before = File.ReadAllBytes(factory);

        var output = await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", argument, "--apply"], 1);
        Assert.That(output, Does.Not.Contain("Verified"));
        Assert.That(File.ReadAllBytes(factory), Is.EqualTo(before));
        Assert.That(File.ReadAllText(service), Is.EqualTo(Service));
    }

    [Test]
    public async Task AddDependency_RequiresAResolvableDependency()
    {
        var service = Write("Service.cs", Service);
        Write("Factory.cs", Factory);

        await TestCli.Run(_directory, ["add-dependency", "Service", "IClock", "--argument", "clock", "--apply"], 1);

        Assert.That(File.ReadAllText(service), Is.EqualTo(Service));
    }
}
