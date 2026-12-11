using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Intellisight.Core.Auth
{
    /// <summary>
    /// Gets tokens from the Azure CLI (<c>az account get-access-token</c>).
    /// Needs no extra assemblies, so it is the fallback when Azure.Identity cannot load.
    /// </summary>
    public sealed class AzureCliTokenProvider : IAccessTokenProvider
    {
        private static readonly Regex SafeTenant = new Regex(@"^[A-Za-z0-9.\-]+$", RegexOptions.Compiled);
        private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(5);

        private readonly string _tenantId;
        private readonly ConcurrentDictionary<string, CachedToken> _cache = new ConcurrentDictionary<string, CachedToken>();

        public AzureCliTokenProvider(string tenantId = null)
        {
            if (!string.IsNullOrWhiteSpace(tenantId))
            {
                tenantId = tenantId.Trim();
                if (!SafeTenant.IsMatch(tenantId))
                {
                    throw new ArgumentException("The tenant ID contains unsupported characters.", nameof(tenantId));
                }
                _tenantId = tenantId;
            }
        }

        public async Task<string> GetTokenAsync(string scope, CancellationToken cancellationToken)
        {
            if (_cache.TryGetValue(scope, out var cached) && cached.ExpiresOn - ExpiryMargin > DateTimeOffset.UtcNow)
            {
                return cached.Token;
            }

            var json = await Task.Run(() => RunAz(scope, cancellationToken), cancellationToken).ConfigureAwait(false);
            var obj = JObject.Parse(json);
            var token = (string)obj["accessToken"];
            if (string.IsNullOrEmpty(token))
            {
                throw new InvalidOperationException("The Azure CLI did not return an access token.");
            }

            _cache[scope] = new CachedToken { Token = token, ExpiresOn = ReadExpiry(obj) };
            return token;
        }

        private static DateTimeOffset ReadExpiry(JObject obj)
        {
            // Newer CLI versions return expires_on (Unix seconds); older ones return expiresOn (local time).
            var unix = obj["expires_on"];
            if (unix != null && long.TryParse(unix.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
            {
                return DateTimeOffset.FromUnixTimeSeconds(seconds);
            }

            var local = (string)obj["expiresOn"];
            if (local != null && DateTime.TryParse(local, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed))
            {
                return new DateTimeOffset(parsed);
            }

            return DateTimeOffset.UtcNow.AddMinutes(30);
        }

        private string RunAz(string scope, CancellationToken cancellationToken)
        {
            var arguments = "account get-access-token --scope \"" + scope + "\" --output json";
            if (_tenantId != null)
            {
                arguments += " --tenant " + _tenantId;
            }

            var isWindows = Path.DirectorySeparatorChar == '\\';
            var startInfo = new ProcessStartInfo
            {
                // On Windows "az" is az.cmd, which has to be launched through cmd.exe.
                FileName = isWindows ? "cmd.exe" : "az",
                Arguments = isWindows ? "/c az " + arguments : arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using (var process = new Process { StartInfo = startInfo })
            {
                try
                {
                    process.Start();
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("Could not start the Azure CLI. Install it and run 'az login'. " + ex.Message, ex);
                }

                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();

                using (cancellationToken.Register(() => TryKill(process)))
                {
                    if (!process.WaitForExit(60000))
                    {
                        TryKill(process);
                        throw new TimeoutException("The Azure CLI did not respond within 60 seconds.");
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                if (process.ExitCode != 0)
                {
                    var error = stderr.Result.Trim();
                    throw new InvalidOperationException(
                        "Azure CLI sign-in failed. Run 'az login' and try again." +
                        (error.Length > 0 ? " " + error : string.Empty));
                }

                return stdout.Result;
            }
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch
            {
                // The process already exited.
            }
        }

        private sealed class CachedToken
        {
            public string Token;
            public DateTimeOffset ExpiresOn;
        }
    }
}
