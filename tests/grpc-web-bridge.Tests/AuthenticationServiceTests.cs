#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =============================================================================

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using FluentAssertions;
using GrpcWebBridge.Domain;
using GrpcWebBridge.Domain.Exceptions;
using GrpcWebBridge.Services;
using GrpcWebBridge.Utilities;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using Xunit;

namespace GrpcWebBridge.Tests;

/// <summary>
/// Tests for the AuthenticationService class.
/// </summary>
public sealed class AuthenticationServiceTests
{
    private readonly ILogger<AuthenticationService> _mockLogger;
    private readonly AuthenticationService _service;

    /// <summary>
    /// Initializes a new instance of the AuthenticationServiceTests class.
    /// </summary>
    public AuthenticationServiceTests()
    {
        _mockLogger = Substitute.For<ILogger<AuthenticationService>>();
        _service = new AuthenticationService(_mockLogger);
    }

    /// <summary>
    /// Tests the AuthenticateApiKey method with valid credentials.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void AuthenticateApiKey_WithValidCredentials_ReturnsAuthenticatedContext()
    {
        // Arrange & Act
        var context = _service.AuthenticateApiKey("sk-test-api-key", "user-42");

        // Assert
        context.IsAuthenticated.Should().BeTrue();
        context.UserId.Should().Be("user-42");
        context.Scheme.Should().Be(AuthenticationScheme.ApiKey);
        context.IsExpired.Should().BeFalse();
    }

    /// <summary>
    /// Tests the AuthenticateApiKey method with an empty API key.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void AuthenticateApiKey_WithEmptyKey_ThrowsGrpcWebBridgeException()
    {
        // Arrange & Act
        var act = () => _service.AuthenticateApiKey(string.Empty, "user-42");

        // Assert
        act.Should().Throw<GrpcWebBridgeException>()
           .Which.ErrorCode.Should().Be("INVALID_API_KEY");
    }

    /// <summary>
    /// Tests the AuthenticateCustom method with credentials.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void AuthenticateCustom_WithCredentials_AddsClaimsToContext()
    {
        // Arrange
        var credentials = new Dictionary<string, string>
        {
            ["tenant_id"] = "acme-corp",
            ["region"] = "us-east-1"
        };

        // Act
        var context = _service.AuthenticateCustom("svc-account", credentials);

        // Assert
        context.IsAuthenticated.Should().BeTrue();
        context.GetClaim("tenant_id").Should().Be("acme-corp");
        context.GetClaim("region").Should().Be("us-east-1");
    }

    /// <summary>
    /// Tests the AuthenticateCustom method with empty credentials.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void AuthenticateCustom_WithEmptyCredentials_ThrowsGrpcWebBridgeException()
    {
        // Arrange & Act
        var act = () => _service.AuthenticateCustom("user", new Dictionary<string, string>());

        // Assert
        act.Should().Throw<GrpcWebBridgeException>()
           .Which.ErrorCode.Should().Be("INVALID_CREDENTIALS");
    }

    /// <summary>
    /// Tests the ValidateContext method with a null context.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void ValidateContext_WithNullContext_ReturnsFalse()
    {
        // Arrange & Act
        var result = _service.ValidateContext(null!);

        // Assert
        result.Should().BeFalse();
    }

    /// <summary>
    /// Tests the AuthorizeRole method with a context holding a matching role.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void AuthorizeRole_WithContextHoldingMatchingRole_ReturnsTrue()
    {
        // Arrange
        var context = _service.AuthenticateApiKey("key-abc", "admin-user");
        context.AddRole("administrator");

        // Act
        var result = _service.AuthorizeRole(context, "administrator");

        // Assert
        result.Should().BeTrue();
    }

    /// <summary>
    /// Tests the ExtractBearerToken method with a header containing a bearer token.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void ExtractBearerToken_WithBearerPrefix_ReturnsRawToken()
    {
        // Arrange
        const string header = "Bearer eyJhbGciOiJIUzI1NiJ9";

        // Act
        var token = _service.ExtractBearerToken(header);

        // Assert
        token.Should().Be("eyJhbGciOiJIUzI1NiJ9");
    }

    /// <summary>
    /// Tests the ExtractBearerToken method with a null header.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void ExtractBearerToken_WithNullHeader_ReturnsNull()
    {
        // Arrange & Act
        var token = _service.ExtractBearerToken(null);

        // Assert
        token.Should().BeNull();
    }

    /// <summary>
    /// Tests that a bearer token carrying a standard JWT role claim grants that role.
    /// </summary>
    /// <param name="claimType">The JWT claim type carrying the role.</param>
    /// <returns>No return value.</returns>
    [Theory]
    [InlineData("role")]
    [InlineData("roles")]
    [InlineData(ClaimTypes.Role)]
    public void AuthorizeRole_WithBearerTokenRoleClaim_ReturnsTrue(string claimType)
    {
        // Arrange
        var token = CreateSignedToken(new Claim(claimType, "admin"));
        var context = _service.AuthenticateBearer(token, "user-7");

        // Act
        var result = _service.AuthorizeRole(context, "admin");

        // Assert
        result.Should().BeTrue();
    }

    /// <summary>
    /// Tests that a cached context past its expiration is not returned and is evicted.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void GetCachedContext_WhenCachedContextExpired_ReturnsNull()
    {
        // Arrange
        var context = _service.AuthenticateCustom("svc-account", new Dictionary<string, string> { ["tenant_id"] = "acme" });
        context.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);

        // Act
        var cached = _service.GetCachedContext(context.Id);

        // Assert
        cached.Should().BeNull();
    }

    /// <summary>
    /// Tests that a cached context that has not expired is still returned.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void GetCachedContext_WhenCachedContextActive_ReturnsContext()
    {
        // Arrange
        var context = _service.AuthenticateCustom("svc-account", new Dictionary<string, string> { ["tenant_id"] = "acme" });

        // Act
        var cached = _service.GetCachedContext(context.Id);

        // Assert
        cached.Should().BeSameAs(context);
    }

    /// <summary>
    /// Tests that the raw API key never appears in any log message.
    /// </summary>
    /// <returns>No return value.</returns>
    [Fact]
    public void AuthenticateApiKey_LogMessages_DoNotContainRawKey()
    {
        // Arrange
        const string apiKey = "sk-test-log-capture-key";
        var logger = new CapturingLogger();
        var service = new AuthenticationService(logger);

        // Act
        service.AuthenticateApiKey(apiKey, "user-42");

        // Assert
        logger.Messages.Should().NotBeEmpty();
        var fingerprint = CryptographyUtility.ComputeSha256(apiKey)[..12];
        logger.Messages.Should().NotContain(message => message.Contains(apiKey, StringComparison.Ordinal));
        logger.Messages.Should().Contain(message => message.Contains(fingerprint, StringComparison.Ordinal));
    }

    private static string CreateSignedToken(params Claim[] claims)
    {
        var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: null,
            audience: null,
            claims: claims,
            notBefore: null,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class CapturingLogger : ILogger<AuthenticationService>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
