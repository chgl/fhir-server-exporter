using System.Net.Http.Headers;
using System.Text;
using Duende.AccessTokenManagement;
using Microsoft.Extensions.Options;

namespace FhirServerExporter;

public interface IAuthHeaderProvider
{
    Task<AuthenticationHeaderValue?> GetAuthHeaderAsync(CancellationToken cancelToken = default);
}

public class AuthHeaderProvider : IAuthHeaderProvider
{
    public const string HttpClientName = "fhir.client";

    private readonly IClientCredentialsTokenManager tokenService;
    private readonly AuthConfig config;
    private readonly ILogger<AuthHeaderProvider> log;

    /// <summary>
    /// A header built once from static credentials (basic auth or a fixed bearer token).
    /// If set, it takes precedence over OAuth.
    /// </summary>
    private readonly AuthenticationHeaderValue? staticAuthHeader;

    public AuthHeaderProvider(
        IOptions<AuthConfig> config,
        IClientCredentialsTokenManager tokenService,
        ILogger<AuthHeaderProvider> logger
    )
    {
        this.config = config.Value;
        this.tokenService = tokenService;
        log = logger;

        staticAuthHeader = CreateBasicAuthHeader() ?? CreateBearerTokenHeader();
    }

    public Task<AuthenticationHeaderValue?> GetAuthHeaderAsync(
        CancellationToken cancelToken = default
    ) =>
        staticAuthHeader is not null
            ? Task.FromResult<AuthenticationHeaderValue?>(staticAuthHeader)
            : GetOAuthHeaderAsync(cancelToken);

    private async Task<AuthenticationHeaderValue?> GetOAuthHeaderAsync(
        CancellationToken cancelToken
    )
    {
        if (config.OAuth.TokenUrl is null)
        {
            return null;
        }

        var token = await tokenService.GetAccessTokenAsync(
            ClientCredentialsClientName.Parse(HttpClientName),
            ct: cancelToken
        );

        if (token.Token?.AccessToken is null)
        {
            log.LogError("Failed to get oauth token.");
            return null;
        }

        return new AuthenticationHeaderValue("Bearer", token.Token.AccessToken);
    }

    private AuthenticationHeaderValue? CreateBasicAuthHeader()
    {
        var username = config.Basic.Username;
        var password = config.Basic.Password;

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return null;
        }

        log.LogDebug("Using basic auth");
        var credentials = Encoding.ASCII.GetBytes($"{username}:{password}");
        return new AuthenticationHeaderValue("Basic", Convert.ToBase64String(credentials));
    }

    private AuthenticationHeaderValue? CreateBearerTokenHeader()
    {
        if (string.IsNullOrWhiteSpace(config.BearerToken))
        {
            return null;
        }

        log.LogDebug("Using static bearer token");
        return new AuthenticationHeaderValue("Bearer", config.BearerToken);
    }
}
