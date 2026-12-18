using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.Refactor.ChangeSignature;

[TestFixture]
public class ThreadParameterCliTests
{
    private const string Import = "using System.Threading; ";
    private const string Source = "class Source { public void Send(CancellationToken token) { } } ";
    private const string Job = "class Job { public void Load(Source s) => s.Send(CancellationToken.None); } ";
    private const string Root = "class Root { public void Run(Job job, Source s, CancellationToken stop) => job.Load(s); }";
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-thread-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string Write(string name, string source)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllText(path, source, Encoding.Unicode);
        return path;
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Thread_FollowsBothInterfacesAndUsesEachCallersOwnParameter(string mode, bool apply)
    {
        const string contract = Import + "interface IJob { void Load(Source owner); void Load(int id); }";
        const string impl = Import + Source + "class Job : IJob { public void Load(Source s) => s.Send(token: CancellationToken.None); public void Load(int id) { } }";
        const string chain = Import + "interface IQueue { void Enqueue(IJob job, Source s); } "
            + "class Queue : IQueue { public void Enqueue(IJob job, Source s) { job.Load(owner: s); job.Load(1); } }";
        const string entry = Import + "class App { public void Run(IQueue q, IJob job, Source s, CancellationToken stop) => q.Enqueue(job, s); "
            + "public void Sync(Job job, Source s, CancellationToken @event) => job.Load(s); }";
        const string unrelated = "class Other { void Load(Source s) { } string Name => nameof(Job.Load); }";
        var api = Write("IJob.cs", contract);
        var source = Write("Job.cs", impl);
        var middle = Write("Queue.cs", chain);
        var root = Write("App.cs", entry);
        var other = Write("Other.cs", unrelated);
        var untouched = File.ReadAllBytes(other);

        var output = await TestCli.Run(_directory, ["change-signature", "Job.Load(Source)",
            "--thread", "token", "--from", "CancellationToken.None", mode], 0);

        Assert.That(output, Does.Contain("declarations: 4, call sites: 3"));
        Assert.That(output, Does.Contain(".stop").And.Contain(".@event"));
        Assert.That(output.Contains("Verified 4 written files"), Is.EqualTo(apply));
        Assert.That(File.ReadAllText(api), Is.EqualTo(apply ? contract.Replace("Source owner)", "Source owner, CancellationToken token)") : contract));
        Assert.That(File.ReadAllText(source), Is.EqualTo(apply
            ? impl.Replace("Source s)", "Source s, CancellationToken token)").Replace("token: CancellationToken.None", "token: token")
            : impl));
        Assert.That(File.ReadAllText(middle), Is.EqualTo(apply
            ? chain.Replace("Source s)", "Source s, CancellationToken token)").Replace("owner: s)", "owner: s, token: token)")
            : chain));
        Assert.That(File.ReadAllText(root), Is.EqualTo(apply
            ? entry.Replace("Enqueue(job, s)", "Enqueue(job, s, stop)").Replace("Load(s)", "Load(s, @event)")
            : entry));
        Assert.That(File.ReadAllBytes(source).AsSpan().StartsWith(Encoding.Unicode.GetPreamble()), Is.True);
        Assert.That(File.ReadAllBytes(other), Is.EqualTo(untouched));
    }

    [Test]
    public async Task Thread_CoversSharedAndRecursiveCallersOnceAndQualifiesMissingImports()
    {
        var leaf = Write("Job.cs", Import + Source + Job);
        var mid = Write("Middle.cs", "class Middle { void Inner(Job j, Source s) { j.Load(s); } "
            + "public void Outer(Job j, Source s) { Inner(j,s); j.Load(s); if (s == null) Outer(j,s); } }");
        var root = Write("Root.cs", Import + "class Root { void Start(Middle m, Job j, Source s, CancellationToken source) => m.Outer(j,s); }");

        var output = await TestCli.Run(_directory, ["--summary", "change-signature", "Job.Load",
            "--thread", "ct", "--from", "CancellationToken.None", "--apply"], 0);

        Assert.That(output, Does.Contain("threaded ct into Job.Load and updated 5 calls").And.Contain("Verified 3 files"));
        Assert.That(File.ReadAllText(leaf), Does.Contain("s.Send(ct)"));
        Assert.That(File.ReadAllText(mid), Is.EqualTo("class Middle { void Inner(Job j, Source s, System.Threading.CancellationToken ct) { j.Load(s, ct); } "
            + "public void Outer(Job j, Source s, System.Threading.CancellationToken ct) { Inner(j,s, ct); j.Load(s, ct); if (s == null) Outer(j,s, ct); } }"));
        Assert.That(File.ReadAllText(root), Does.Contain("m.Outer(j,s, source)"));
    }

    [TestCase("CancellationToken.None")]
    [TestCase("default(CancellationToken)")]
    [TestCase("default")]
    public async Task Thread_ReplacesOneArgumentWithoutEditingCommentsOrStrings(string value)
    {
        var body = Job.Replace("CancellationToken.None", value);
        var file = Write("Job.cs", Import + Source + body + Root + " // " + value);
        var text = Write("Note.cs", $"class Note {{ string Message => \"{value}\"; }}");

        await TestCli.Run(_directory, ["change-signature", "Job.Load", "--thread", "ct", "--from", value, "--apply"], 0);

        Assert.That(File.ReadAllText(file), Does.Contain("s.Send(ct)").And.EndWith("// " + value));
        Assert.That(File.ReadAllText(text), Does.Contain($"\"{value}\""));
    }

    [Test]
    public async Task Thread_UsesTheNamedScalarInsteadOfAnUnrelatedIntAndSeesAnEarlierRename()
    {
        const string input = "class Api { int Page(int size) => size; int Read() => Page(25); "
            + "int Load(int id) => Read(); int List(int id, int limit) => Load(id); }";
        var path = Write("Api.cs", input);

        await TestCli.Run(_directory, ["refactor", "rename", "Api.Read", "Fetch", "--then",
            "change-signature", "Api.Fetch()", "--thread", "limit", "--from", "25", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Is.EqualTo("class Api { int Page(int size) => size; int Fetch(int limit) => Page(limit); "
            + "int Load(int id, int limit) => Fetch(limit); int List(int id, int limit) => Load(id, limit); }"));
    }

    [Test]
    public async Task Thread_PreservesParameterTypesAcrossAliasesAndOverrides()
    {
        Write("Job.cs", Import + Source + Job);
        var path = Write("Queue.cs", "using Token = System.Threading.CancellationToken; abstract class Base { public abstract void Run(Job job, Source s); } "
            + "class Queue : Base { public override void Run(Job job, Source s) => job.Load(s); } "
            + "class App { void Start(Base q, Job job, Source s, Token origin) => q.Run(job, s); }");

        await TestCli.Run(_directory, ["change-signature", "Job.Load", "--thread", "ct", "--from", "CancellationToken.None", "--apply"], 0);

        Assert.That(File.ReadAllText(path), Does.Contain("Run(Job job, Source s, Token ct);")
            .And.Contain("Run(Job job, Source s, Token ct) => job.Load(s, ct)").And.Contain("q.Run(job, s, origin)"));
    }

    [TestCase("void Run(Job j, Source s, CancellationToken a, CancellationToken b) => j.Load(s);", "Choose one")]
    [TestCase("void Run(Job j, Source s, ref CancellationToken a) => j.Load(s);", "Choose one")]
    [TestCase("void Run(Job j, Source s) => j.Load(s);", "No caller")]
    [TestCase("void Run(Job j, Source s) { j.Load(s); Run(j,s); }", "No caller")]
    [TestCase("void Run(Job j, Source s) { var ct = 4; j.Load(s); }", "identifier")]
    [TestCase("void Run(Job j, Source s = null) => j.Load(s);", "optional")]
    [TestCase("System.Action<Source> Run(Job j) => j.Load;", "method group")]
    [TestCase("void Run(Job j, Source s, CancellationToken stop) { System.Action a = () => j.Load(s); }", "ordinary methods")]
    [TestCase("void Run(Job j, Source s, CancellationToken stop) { void Local() => j.Load(s); Local(); }", "ordinary methods")]
    [TestCase("void Run(Job j, Source s) => j.Load(s); void Start() { System.Action<Job,Source> a = Run; }", "method group")]
    [TestCase("void Run(Job j, Source s) => j.Load(s); void Start(dynamic obj) => obj.Run();", "unresolved")]
    public async Task UncertainCaller_BlocksAllWritesIncludingEarlierSteps(string member, string error)
    {
        var job = Write("Job.cs", Import + Source + Job + Root);
        var other = Write("Other.cs", Import + "class Other { " + member + " }");
        var before = File.ReadAllBytes(job);
        var original = File.ReadAllBytes(other);

        var output = await TestCli.Run(_directory, ["refactor", "rename", "Job.Load", "Fetch", "--then",
            "change-signature", "Job.Fetch", "--thread", "ct", "--from", "CancellationToken.None", "--apply"], 1);

        Assert.That(output, Does.Contain(error).IgnoreCase);
        Assert.That(File.ReadAllBytes(job), Is.EqualTo(before));
        Assert.That(File.ReadAllBytes(other), Is.EqualTo(original));
    }

    [TestCase("s.Send(CancellationToken.None); s.Send(CancellationToken.None);", "CancellationToken.None", "ct")]
    [TestCase("s.Send(CancellationToken.None);", "None", "ct")]
    [TestCase("s.Send(CancellationToken.None);", "CancellationToken.None", "class")]
    [TestCase("s.Send(CancellationToken.None);", "CancellationToken.None", "invalid token")]
    [TestCase("s.Send(CancellationToken.None);", "CancellationToken.None", "s")]
    [TestCase("s.Send(new CancellationToken());", "new CancellationToken()", "ct")]
    [TestCase("var x = CancellationToken.None; s.Send(x);", "x", "ct")]
    [TestCase("System.Action a = () => s.Send(CancellationToken.None);", "CancellationToken.None", "ct")]
    public async Task UnsafeOrMissingArgument_LeavesSourceUnchanged(string body, string old, string name)
    {
        var file = Write("Job.cs", Import + Source + "class Job { public void Load(Source s) { " + body + " } } " + Root);
        var before = File.ReadAllBytes(file);

        await TestCli.Run(_directory, ["change-signature", "Job.Load", "--thread", name, "--from", old, "--apply"], 1);

        Assert.That(File.ReadAllBytes(file), Is.EqualTo(before));
    }

    [Test]
    public async Task Thread_RejectsIncompleteIntermediateCoverage()
    {
        var file = Write("Job.cs", Import + Source + Job + "class Queue { public void Run(Job j, Source s) => j.Load(s); } "
            + "class Root { void Start(Queue q, Job j, Source s, CancellationToken value) => q.Run(j, s); }");
        Write("Legacy.vb", "Class Legacy\nSub Click(q As Queue)\nq.Run(Nothing, Nothing)\nEnd Sub\nEnd Class");
        var before = File.ReadAllBytes(file);

        var output = await TestCli.Run(_directory, ["change-signature", "Job.Load", "--thread", "ct",
            "--from", "CancellationToken.None", "--apply"], 1);

        Assert.That(output, Does.Contain("VB reference"));
        Assert.That(File.ReadAllBytes(file), Is.EqualTo(before));
    }
}
