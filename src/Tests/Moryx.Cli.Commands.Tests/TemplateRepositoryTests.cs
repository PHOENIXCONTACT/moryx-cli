using Moryx.Cli.Templates;

namespace Moryx.Cli.Commands.Tests
{
    public class TemplateRepositoryTests
    {
        [Test]
        public void ExecCommandLine_ShouldRunCommandAndReportOutput()
        {
            var output = new List<string>();

            var exitCode = TemplateRepository.ExecCommandLine("echo hello \"quoted world\"", output.Add);

            Assert.That(exitCode, Is.EqualTo(0));
            Assert.That(output, Has.Some.Contains("hello"));
        }
    }
}
