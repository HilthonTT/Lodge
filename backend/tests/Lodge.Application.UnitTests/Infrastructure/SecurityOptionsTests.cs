using Lodge.Infrastructure.Authentication;
using Lodge.Infrastructure.Emails;
using MailKit.Security;

namespace Lodge.Application.UnitTests.Infrastructure;

public class SecurityOptionsTests
{
    [Theory]
    [InlineData(587, "secret", SecureSocketOptions.StartTls)]
    [InlineData(25, "secret", SecureSocketOptions.StartTls)]
    [InlineData(465, "secret", SecureSocketOptions.SslOnConnect)]
    [InlineData(465, null, SecureSocketOptions.SslOnConnect)]
    [InlineData(1025, null, SecureSocketOptions.StartTlsWhenAvailable)]
    public void Smtp_Should_RequireTls_WheneverAPasswordIsSent(int port, string? password, SecureSocketOptions expected) =>
        EmailService.GetSocketOptions(new MailOptions { SmtpPort = port, SmtpPassword = password }).Should().Be(expected);

    [Theory]
    [InlineData("development-only-signing-key-change-me-0123456789", true)]
    [InlineData("a-real-secret-key-that-nobody-else-knows-123", false)]
    public void TheDevelopmentJwtKey_Should_BeRecognised(string key, bool expected) =>
        new JwtOptions { SecurityKey = key }.UsesDevelopmentKey.Should().Be(expected);
}
