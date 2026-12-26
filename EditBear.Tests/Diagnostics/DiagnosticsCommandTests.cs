using System.Diagnostics;
using EditBear.Diagnostics;
using NUnit.Framework;

namespace EditBear.Tests.Diagnostics;

[NonParallelizable]
public class DiagnosticsCommandTests
{
    [Test]
    public void UnexpectedFailureIsLoggedOnceWithoutExposingInput()
    {
        // Arrange
        using var log = new StringWriter();
        using var listener = new TextWriterTraceListener(log);
        using var error = new StringWriter();
        using var input = new FailingReader(new InvalidOperationException("Sensitive value"));
        var sut = new DiagnosticsCommand(input, TextWriter.Null, error, new ReportBuildUseCase(), new ReportTestsUseCase());
        Trace.Listeners.Add(listener);

        try
        {
            // Act
            var status = sut.Run(["diagnostics"]);

            // Assert
            Assert.That(status, Is.EqualTo(1));
            Assert.That(error.ToString(), Does.StartWith("Unexpected EditBear failure").And.Not.Contain("Sensitive value"));
            Assert.That(log.ToString().Split("InvalidOperationException"), Has.Length.EqualTo(2));
            Assert.That(log.ToString(), Does.Not.Contain("Sensitive value"));
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }
    }

    [Test]
    public void CancellationPropagates()
    {
        // Arrange
        using var error = new StringWriter();
        using var input = new FailingReader(new OperationCanceledException());
        var sut = new DiagnosticsCommand(input, TextWriter.Null, error, new ReportBuildUseCase(), new ReportTestsUseCase());

        // Act
        var failure = Assert.Throws<OperationCanceledException>(() => sut.Run(["diagnostics"]));

        // Assert
        Assert.That(failure, Is.Not.Null);
        Assert.That(error.ToString(), Is.Empty);
    }
}
