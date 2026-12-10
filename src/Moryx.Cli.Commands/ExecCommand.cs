using System.Net;
using Moryx.Cli.Commands.Options;
using System.Net.Http.Json;

namespace Moryx.Cli.Commands
{
    public static class ExecCommand
    {
        public static CommandResult Exec(ExecOptions options)
        {
            if (options?.Command?.ToLower() == "post-setup")
            {
                using var httpClient = new HttpClient(new HttpClientHandler
                {
                    Proxy = new WebProxy { BypassProxyOnLocal = true }
                });
                return PostSetup(options, httpClient);
            }
            else
            {
                return CommandResult.WithError($"Unknown command {options?.Command}");
            }
        }

        internal static CommandResult PostSetup(ExecOptions options, HttpClient httpClient)
        {
            try
            {
                // The first call creates the databases and is the one that is evaluated.
                // The second call is only a retry, e.g. for databases that depend on others.
                var createResult = CreateDatabases(options, httpClient);
                if (createResult != null)
                {
                    return createResult;
                }
                httpClient.PostAsync($"{options.Endpoint}/databases/createall", null).GetAwaiter().GetResult();

                var httpResponse = httpClient.GetAsync($"{options.Endpoint}/modules").GetAwaiter().GetResult();
                if (!httpResponse.IsSuccessStatusCode)
                {
                    return CommandResult.WithError($"Reading modules failed: {(int)httpResponse.StatusCode} {httpResponse.ReasonPhrase}");
                }
                var modules = httpResponse.Content.ReadFromJsonAsync<ModuleResponse[]>().GetAwaiter().GetResult();

                if (modules != null)
                {
                    var tasks = new List<Task<HttpResponseMessage>>();
                    foreach (var module in modules.Where(m => m.HealthState?.ToLower() == "failure").ToList())
                    {
                        tasks.Add(httpClient.PostAsync($"{options.Endpoint}/modules/{module.Name}/reincarnate", null));
                    }
                    Task.WaitAll(tasks.ToArray());

                    var failed = tasks.Count(t => !t.Result.IsSuccessStatusCode);
                    if (failed > 0)
                    {
                        return CommandResult.WithError($"Restarting {failed} module(s) failed. Check the application log for details.");
                    }
                }
                return CommandResult.IsOk($"Database creation requested and module restart triggered. " +
                                          $"Check the application log for errors or the databases at {options.Endpoint}/CommandCenter#/databases");
            }
            catch (Exception ex)
            {
                return CommandResult.WithError(ex.Message);
            }
        }

        /// <summary>
        /// MORYX answers 'createall' with status 200 even if a database could not be created.
        /// The failure is only reported in the body, so it has to be evaluated here.
        /// </summary>
        private static CommandResult? CreateDatabases(ExecOptions options, HttpClient httpClient)
        {
            var response = httpClient.PostAsync($"{options.Endpoint}/databases/createall", null).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
            {
                return CommandResult.WithError($"Creating databases failed: {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            var invocation = response.Content.ReadFromJsonAsync<InvocationResponse>().GetAwaiter().GetResult();
            if (invocation is { Success: false })
            {
                return CommandResult.WithError($"Creating databases failed: {invocation.ErrorMessage}");
            }
            return null;
        }
    }

    internal class ModuleResponse
    {
        public string? Name { get; set; }

        public string? HealthState { get; set; }
    }

    internal class InvocationResponse
    {
        public bool Success { get; set; } = true;

        public string? ErrorMessage { get; set; }
    }
}
