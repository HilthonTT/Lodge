using Lodge.Domain.Users;

namespace Lodge.Domain.UnitTests.Users;

public class AccountDeletionTests
{
    private static readonly DateTime UtcNow = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Delete_Should_AnonymizeThePersonalData()
    {
        var user = User.Create(
            FirstName.Create("Jane").Value,
            LastName.Create("Doe").Value,
            Email.Create("jane@lodge.dev").Value,
            "hash",
            Guid.NewGuid());
        user.ChangeBio("I love travelling.");
        user.SetSuperhost(true);
        user.BeginTwoFactorSetup("protected-secret");
        user.EnableTwoFactor(UtcNow, 1);

        user.Delete(UtcNow);

        user.FirstName.Value.Should().Be(User.DeletedFirstName);
        user.LastName.Value.Should().Be(User.DeletedLastName);
        user.FullName.Should().Be(User.DeletedDisplayName);
        user.Email.Value.Should().Be(User.DeletedEmail(user.Id));
        user.Bio.Should().BeNull();
        user.ImageId.Should().BeNull();
        user.HasPassword.Should().BeFalse();
        user.TwoFactorEnabled.Should().BeFalse();
        user.TwoFactorSecret.Should().BeNull();
        user.IsSuperhost.Should().BeFalse();
        user.Deleted.Should().BeTrue();
        user.DeletedOnUtc.Should().Be(UtcNow);
    }

    [Fact]
    public void Delete_Should_GiveEveryUserAUniqueValidTombstoneAddress()
    {
        User first = CreateUser("first@lodge.dev");
        User second = CreateUser("second@lodge.dev");

        first.Delete(UtcNow);
        second.Delete(UtcNow);

        first.Email.Should().NotBe(second.Email);
        Email.Create(first.Email.Value).IsSuccess.Should().BeTrue();
        first.Email.Value.Should().EndWith(".invalid");
    }

    [Fact]
    public void Delete_Should_KeepTheFirstDeletionTime()
    {
        User user = CreateUser("jane@lodge.dev");

        user.Delete(UtcNow);
        user.Delete(UtcNow.AddDays(1));

        user.DeletedOnUtc.Should().Be(UtcNow);
    }

    private static User CreateUser(string email) => User.Create(
        FirstName.Create("First").Value,
        LastName.Create("Last").Value,
        Email.Create(email).Value,
        "hash");
}
