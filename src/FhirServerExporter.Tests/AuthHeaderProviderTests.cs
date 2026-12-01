using AwesomeAssertions;
using Duende.AccessTokenManagement;
using FakeItEasy;
using FhirServerExporter;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

public class AuthHeaderProviderTests
{
    [Fact]
    public async System.Threading.Tasks.Task GetAuthHeaderAsync_WithNoAuthConfigured_ShouldReturnNull()
    {
        var sut = CreateSut(new AuthConfig());

        var header = await sut.GetAuthHeaderAsync();

        header.Should().BeNull();
    }

    [Fact]
    public async System.Threading.Tasks.Task GetAuthHeaderAsync_WithBasicAuth_ShouldReturnBasicHeader()
    {
        var sut = CreateSut(
            new AuthConfig
            {
                Basic = new() { Username = "user", Password = "pass" },
            }
        );

        var header = await sut.GetAuthHeaderAsync();

        header!.Scheme.Should().Be("Basic");
        header.Parameter.Should().Be("dXNlcjpwYXNz");
    }

    [Fact]
    public async System.Threading.Tasks.Task GetAuthHeaderAsync_WithBearerToken_ShouldReturnBearerHeader()
    {
        var sut = CreateSut(new AuthConfig { BearerToken = "token" });

        var header = await sut.GetAuthHeaderAsync();

        header!.Scheme.Should().Be("Bearer");
        header.Parameter.Should().Be("token");
    }

    [Fact]
    public async System.Threading.Tasks.Task GetAuthHeaderAsync_WithBasicAndBearer_ShouldPreferBasic()
    {
        var sut = CreateSut(
            new AuthConfig
            {
                Basic = new() { Username = "user", Password = "pass" },
                BearerToken = "token",
            }
        );

        var header = await sut.GetAuthHeaderAsync();

        header!.Scheme.Should().Be("Basic");
    }

    private static AuthHeaderProvider CreateSut(AuthConfig config) =>
        new(
            Options.Create(config),
            A.Fake<IClientCredentialsTokenManager>(),
            A.Fake<ILogger<AuthHeaderProvider>>()
        );
}
