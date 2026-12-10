using System.Net;
using System.Net.Http.Json;
using Moryx.Cli.Commands.Options;

namespace Moryx.Cli.Commands.Tests
{
    public class ExecCommandTests
    {
        private const string Endpoint = "https://localhost:5000";

        private static readonly ExecOptions Options = new() { Command = "post-setup", Endpoint = Endpoint };

        [Test]
        public void PostSetup_AllRequestsSucceed_ReturnsSuccessWithLink()
        {
            var handler = new FakeHandler();

            var result = ExecCommand.PostSetup(Options, new HttpClient(handler));

            Assert.That(result.Errors, Is.Empty);
            Assert.That(result.Success, Does.Contain($"{Endpoint}/CommandCenter#/databases"));
        }

        [Test]
        public void PostSetup_CreateAllReportsFailureInBody_ReturnsError()
        {
            var handler = new FakeHandler
            {
                CreateAll = _ => Json(new { Success = false, ErrorMessage = "unable to open database file" })
            };

            var result = ExecCommand.PostSetup(Options, new HttpClient(handler));

            Assert.That(result.Errors, Has.Count.EqualTo(1));
            Assert.That(result.Errors[0], Does.Contain("unable to open database file"));
            Assert.That(result.Success, Is.Null);
        }

        [Test]
        public void PostSetup_CreateAllReturnsErrorStatus_ReturnsError()
        {
            var handler = new FakeHandler { CreateAll = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError) };

            var result = ExecCommand.PostSetup(Options, new HttpClient(handler));

            Assert.That(result.Errors, Has.Count.EqualTo(1));
            Assert.That(result.Errors[0], Does.Contain("500"));
        }

        [Test]
        public void PostSetup_OnlyFirstCreateAllIsEvaluated()
        {
            var calls = 0;
            var handler = new FakeHandler
            {
                CreateAll = _ => ++calls == 1
                    ? Json(new { Success = true })
                    : Json(new { Success = false, ErrorMessage = "already exists" })
            };

            var result = ExecCommand.PostSetup(Options, new HttpClient(handler));

            Assert.That(calls, Is.EqualTo(2));
            Assert.That(result.Errors, Is.Empty);
        }

        [Test]
        public void PostSetup_ReincarnateFails_ReturnsError()
        {
            var handler = new FakeHandler
            {
                Modules = _ => Json(new[] { new { Name = "Broken", HealthState = "Failure" } }),
                Reincarnate = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
            };

            var result = ExecCommand.PostSetup(Options, new HttpClient(handler));

            Assert.That(result.Errors, Has.Count.EqualTo(1));
            Assert.That(result.Errors[0], Does.Contain("1 module"));
        }

        private static HttpResponseMessage Json<T>(T content)
            => new(HttpStatusCode.OK) { Content = JsonContent.Create(content) };

        private class FakeHandler : HttpMessageHandler
        {
            public Func<HttpRequestMessage, HttpResponseMessage> CreateAll { get; set; } = _ => Json(new { Success = true });

            public Func<HttpRequestMessage, HttpResponseMessage> Modules { get; set; } = _ => Json(Array.Empty<object>());

            public Func<HttpRequestMessage, HttpResponseMessage> Reincarnate { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var path = request.RequestUri!.AbsolutePath;
                var response = path switch
                {
                    "/databases/createall" => CreateAll(request),
                    "/modules" => Modules(request),
                    _ when path.EndsWith("/reincarnate") => Reincarnate(request),
                    _ => new HttpResponseMessage(HttpStatusCode.NotFound)
                };
                return Task.FromResult(response);
            }
        }
    }
}
