using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Authentication.Login;
using Lodge.Application.Authentication.Sessions;
using Lodge.Contracts.Authentication;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Users;
using NSubstitute;

namespace Lodge.Application.UnitTests.Authentication;

public class LoginCommandTests
{
    private const string Password = "AbC-123";

    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly IPasswordHashChecker _passwordHashChecker = Substitute.For<IPasswordHashChecker>();
    private static readonly TokenResponse Tokens = new("access-token", "refresh-token", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

    private readonly IJwtProvider _jwtProvider = Substitute.For<IJwtProvider>();
    private readonly ISessionService _sessionService = Substitute.For<ISessionService>();
    private readonly LoginCommandHandler _handler;

    public LoginCommandTests()
    {
        _passwordHashChecker.HashesMatch("hash", Password).Returns(true);
        _sessionService.Start(Arg.Any<User>()).Returns(Tokens);
        _jwtProvider.CreateTwoFactorChallenge(Arg.Any<User>()).Returns("challenge-token");

        _handler = new LoginCommandHandler(_userRepository, _passwordHashChecker, _jwtProvider, _sessionService);
    }

    [Fact]
    public async Task Handle_Should_ReturnToken_WithoutTwoFactor()
    {
        User user = CreateUser("user@lodge.dev");
        _userRepository.GetByEmailAsync(user.Email, Arg.Any<CancellationToken>()).Returns(user);

        Result<LoginResponse> result = await _handler.Handle(new LoginCommand(user.Email.Value, Password), default);

        result.Value.Should().Be(new LoginResponse("access-token", "refresh-token", Tokens.ExpiresOnUtc, false, null));
    }

    [Fact]
    public async Task Handle_Should_ReturnChallenge_WhenTwoFactorIsEnabled()
    {
        User user = CreateUser("2fa@lodge.dev");
        user.BeginTwoFactorSetup("protected-secret");
        user.EnableTwoFactor(DateTime.UtcNow, 1);
        _userRepository.GetByEmailAsync(user.Email, Arg.Any<CancellationToken>()).Returns(user);

        Result<LoginResponse> result = await _handler.Handle(new LoginCommand(user.Email.Value, Password), default);

        result.Value.Should().Be(new LoginResponse(null, null, null, true, "challenge-token"));
        _sessionService.DidNotReceive().Start(Arg.Any<User>());
    }

    [Fact]
    public async Task Handle_Should_FailCleanly_ForAccountsWithoutPassword()
    {
        var user = User.CreateExternal(
            FirstName.Create("Social").Value,
            LastName.Create("User").Value,
            Email.Create("social@lodge.dev").Value,
            DateTime.UtcNow);
        _userRepository.GetByEmailAsync(user.Email, Arg.Any<CancellationToken>()).Returns(user);
        _passwordHashChecker.HashesMatch(Arg.Any<string?>(), Arg.Any<string?>()).Returns(true);

        Result<LoginResponse> result = await _handler.Handle(new LoginCommand(user.Email.Value, Password), default);

        result.Error.Should().Be(AuthenticationErrors.InvalidEmailOrPassword);
        _passwordHashChecker.Received(1).SimulateCheck(Password);
    }

    [Fact]
    public async Task Handle_Should_DoTheWorkOfAPasswordCheck_ForUnknownAccounts()
    {
        Result<LoginResponse> result = await _handler.Handle(new LoginCommand("nobody@lodge.dev", Password), default);

        result.Error.Should().Be(AuthenticationErrors.InvalidEmailOrPassword);
        _passwordHashChecker.Received(1).SimulateCheck(Password);
    }

    private static User CreateUser(string email) => User.Create(
        FirstName.Create("First").Value,
        LastName.Create("Last").Value,
        Email.Create(email).Value,
        "hash");
}
