using System.Diagnostics;
using EditBear.Diagnostics;
using NUnit.Framework;

namespace EditBear.Tests.Diagnostics;

[NonParallelizable]
public class DiagnosticsCommandTests
{
    private StringWriter? _log;
    private TextWriterTraceListener? _listener;

    [SetUp]
    public void CaptureTrace()
    {
        _log = new StringWriter();
        _listener = new TextWriterTraceListener(_log);
        Trace.Listeners.Add(_listener);
    }

    [TearDown]
    public void RestoreTrace()
    {
        if (_listener != null)
            Trace.Listeners.Remove(_listener);

        _listener?.Dispose();
        _log?.Dispose();
    }

    [Test]
    public void UnexpectedFailureIsLoggedOnceWithoutExposingInput()
    {
        // Arrange
        using var error = new StringWriter();
        using var input = new FailingReader(new InvalidOperationException("Sensitive value"));
        var sut = new DiagnosticsCommandFactory().Create(input, TextWriter.Null, error);

        // Act
        var status = sut.Run(["diagnostics"]);

        // Assert
        var log = _log?.ToString();
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Unexpected EditBear failure").And.Not.Contain("Sensitive value"));
        Assert.That(log?.Split("InvalidOperationException"), Has.Length.EqualTo(2));
        Assert.That(log, Does.Not.Contain("Sensitive value"));
    }

    [Test]
    public void CancellationPropagates()
    {
        // Arrange
        using var error = new StringWriter();
        using var input = new FailingReader(new OperationCanceledException());
        var sut = new DiagnosticsCommandFactory().Create(input, TextWriter.Null, error);

        // Act
        var failure = Assert.Throws<OperationCanceledException>(() => sut.Run(["diagnostics"]));

        // Assert
        Assert.That(failure, Is.Not.Null);
        Assert.That(error.ToString(), Is.Empty);
    }

    [TestCase("diagnostics --unknown", "Use diagnostics [--context] or diagnostics --test|--build [exit code].\n")]
    [TestCase("diagnostics --context 0", "Use diagnostics [--context] or diagnostics --test|--build [exit code].\n")]
    [TestCase("diagnostics --build abc", "--build requires an integer exit code.\n")]
    [TestCase("diagnostics --test 1 2", "--test requires an integer exit code.\n")]
    public void InvalidOptionsFailBeforeReadingInput(string command, string expected)
    {
        // Arrange
        using var input = new FailingReader(new OperationCanceledException());
        using var output = new StringWriter();
        using var error = new StringWriter { NewLine = "\n" };
        var arguments = command
            .Split(' ')
            .ToList();
        var sut = new DiagnosticsCommandFactory().Create(input, output, error);

        // Act
        var status = sut.Run(arguments);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Is.EqualTo(expected));
    }
}
