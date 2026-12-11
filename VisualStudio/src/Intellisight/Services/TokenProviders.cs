using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Intellisight.Core.Auth;
using Intellisight.Options;
using Azure.Core;
using Azure.Identity;

namespace Intellisight.Services
{
    /// <summary>
    /// The token provider the rest of the extension uses. It picks the real provider from the
    /// options, and falls back to the Azure CLI if the Azure.Identity assemblies cannot be
    /// loaded inside Visual Studio (which can happen when another extension loads older copies).
    /// </summary>
    internal sealed class TracerTokenProvider : IAccessTokenProvider
    {
        private readonly object _gate = new object();
        private IAccessTokenProvider _inner;
        private AuthMode _mode = AuthMode.Auto;
        private string _tenantId;
        private bool _identityUnavailable;

        public void Configure(AuthMode mode, string tenantId)
        {
            lock (_gate)
            {
                if (mode == _mode && string.Equals(tenantId, _tenantId, StringComparison.OrdinalIgnoreCase)) return;
                _mode = mode;
                _tenantId = tenantId;
                _inner = null;
            }
        }

        public async Task<string> GetTokenAsync(string scope, CancellationToken cancellationToken)
        {
            try
            {
                return await GetProvider().GetTokenAsync(scope, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsLoadFailure(ex) && !_identityUnavailable)
            {
                lock (_gate)
                {
                    _identityUnavailable = true;
                    _inner = null;
                }
            }

            return await GetProvider().GetTokenAsync(scope, cancellationToken).ConfigureAwait(false);
        }

        private IAccessTokenProvider GetProvider()
        {
            lock (_gate)
            {
                return _inner ?? (_inner = Create());
            }
        }

        private IAccessTokenProvider Create()
        {
            if (_mode == AuthMode.AzureCli || _identityUnavailable)
            {
                return new AzureCliTokenProvider(_tenantId);
            }

            try
            {
                return CreateIdentityProvider(_mode, _tenantId);
            }
            catch (Exception ex) when (IsLoadFailure(ex))
            {
                _identityUnavailable = true;
                return new AzureCliTokenProvider(_tenantId);
            }
        }

        // Kept in its own non-inlined method so a missing Azure.Identity assembly fails here,
        // where it can be caught, rather than when the calling method is JIT-compiled.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static IAccessTokenProvider CreateIdentityProvider(AuthMode mode, string tenantId)
        {
            return new AzureIdentityTokenProvider(mode, tenantId);
        }

        private static bool IsLoadFailure(Exception ex)
        {
            return ex is FileNotFoundException || ex is FileLoadException || ex is TypeLoadException ||
                   ex is MissingMethodException || ex is BadImageFormatException ||
                   (ex is TypeInitializationException && ex.InnerException != null && IsLoadFailure(ex.InnerException));
        }
    }

    /// <summary>Tokens from Azure.Identity: Visual Studio account, Azure CLI, then the browser.</summary>
    internal sealed class AzureIdentityTokenProvider : IAccessTokenProvider
    {
        private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(5);

        private readonly TokenCredential _credential;
        private readonly ConcurrentDictionary<string, AccessToken> _cache = new ConcurrentDictionary<string, AccessToken>();

        public AzureIdentityTokenProvider(AuthMode mode, string tenantId)
        {
            var credentials = new List<TokenCredential>();

            if (mode == AuthMode.Auto)
            {
                var visualStudio = new VisualStudioCredentialOptions();
                var cli = new AzureCliCredentialOptions();
                if (!string.IsNullOrEmpty(tenantId))
                {
                    visualStudio.TenantId = tenantId;
                    cli.TenantId = tenantId;
                }

                credentials.Add(new VisualStudioCredential(visualStudio));
                credentials.Add(new AzureCliCredential(cli));
            }

            credentials.Add(new PersistentBrowserCredential(tenantId));
            _credential = new ChainedTokenCredential(credentials.ToArray());
        }

        public async Task<string> GetTokenAsync(string scope, CancellationToken cancellationToken)
        {
            if (_cache.TryGetValue(scope, out var cached) && cached.ExpiresOn - ExpiryMargin > DateTimeOffset.UtcNow)
            {
                return cached.Token;
            }

            var token = await _credential
                .GetTokenAsync(new TokenRequestContext(new[] { scope }), cancellationToken)
                .ConfigureAwait(false);

            _cache[scope] = token;
            return token.Token;
        }
    }

    /// <summary>
    /// Browser sign-in that remembers which account was used, so Visual Studio does not
    /// open the browser again on every start. Only the account record (no secrets) is written
    /// to disk; tokens stay in the operating system's protected token cache.
    /// </summary>
    internal sealed class PersistentBrowserCredential : TokenCredential
    {
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly InteractiveBrowserCredential _inner;
        private readonly string _recordPath;
        private bool _hasRecord;

        public PersistentBrowserCredential(string tenantId)
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Intellisight");
            var suffix = string.IsNullOrEmpty(tenantId) ? "default" : MakeFileName(tenantId);
            _recordPath = Path.Combine(folder, "account-" + suffix + ".json");

            var options = new InteractiveBrowserCredentialOptions
            {
                TokenCachePersistenceOptions = new TokenCachePersistenceOptions { Name = "Intellisight" },
            };

            if (!string.IsNullOrEmpty(tenantId))
            {
                options.TenantId = tenantId;
            }

            var record = TryLoadRecord();
            if (record != null)
            {
                options.AuthenticationRecord = record;
                _hasRecord = true;
            }

            _inner = new InteractiveBrowserCredential(options);
        }

        public override async ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            if (!_hasRecord)
            {
                await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (!_hasRecord)
                    {
                        var record = await _inner.AuthenticateAsync(requestContext, cancellationToken).ConfigureAwait(false);
                        TrySaveRecord(record);
                        _hasRecord = true;
                    }
                }
                finally
                {
                    _gate.Release();
                }
            }

            return await _inner.GetTokenAsync(requestContext, cancellationToken).ConfigureAwait(false);
        }

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            return Task.Run(() => GetTokenAsync(requestContext, cancellationToken).AsTask(), cancellationToken)
                .GetAwaiter()
                .GetResult();
        }

        private AuthenticationRecord TryLoadRecord()
        {
            try
            {
                if (!File.Exists(_recordPath)) return null;
                using (var stream = File.OpenRead(_recordPath))
                {
                    return AuthenticationRecord.Deserialize(stream);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void TrySaveRecord(AuthenticationRecord record)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_recordPath));
                using (var stream = File.Create(_recordPath))
                {
                    record.Serialize(stream);
                }
            }
            catch (Exception)
            {
                // Not being able to remember the account only costs an extra sign-in next time.
            }
        }

        private static string MakeFileName(string text)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
            {
                text = text.Replace(c, '_');
            }
            return text;
        }
    }
}
