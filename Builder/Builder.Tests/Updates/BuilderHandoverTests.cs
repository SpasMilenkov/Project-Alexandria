using AwesomeAssertions;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class BuilderHandoverTests
{
    [Fact]
    public void Run_passesOnHowTheOtherBuilderEnded() =>
        new BuilderHandover("/bin/sh", ["-c", "exit 42"]).Run(TextWriter.Null).Should().Be(42);

    [Fact]
    public void Run_builderIsGone_saysSo()
    {
        var errors = new StringWriter();

        new BuilderHandover("/no/such/Builder", []).Run(errors).Should().Be(1);

        errors.ToString().Should().Contain("/no/such/Builder could not be started");
    }
}
