using Lodge.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lodge.Persistence.Configurations;

/// <summary>
/// Represents the configuration for the <see cref="UserSession"/> entity.
/// </summary>
internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions");

        builder.HasKey(session => session.Id);

        // Lower-case hex SHA-256 of the current refresh token.
        builder.Property(session => session.RefreshTokenHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.HasIndex(session => session.RefreshTokenHash).IsUnique();

        builder.Property(session => session.UserAgent).HasMaxLength(UserSession.UserAgentMaxLength);

        builder.Property(session => session.IpAddress).HasMaxLength(UserSession.IpAddressMaxLength);

        builder.HasIndex(session => new { session.UserId, session.RevokedOnUtc });

        // Optimistic concurrency (PostgreSQL xmin): two refreshes with the same token cannot both rotate it.
        builder.Property<uint>("Version").IsRowVersion();

        builder.Ignore(session => session.IsRevoked);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(session => session.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
