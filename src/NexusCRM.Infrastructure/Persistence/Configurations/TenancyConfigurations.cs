using NexusCRM.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NexusCRM.Infrastructure.Persistence.Configurations;

public sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenants");
        builder.HasKey(tenant => tenant.Id);

        builder.Property(tenant => tenant.Name).HasMaxLength(Tenant.NameMaxLength).IsRequired();
        builder.Property(tenant => tenant.Slug).HasMaxLength(Tenant.SlugMaxLength).IsRequired();
        builder.Property(tenant => tenant.Plan).HasConversion<string>().HasMaxLength(16).IsRequired();

        // The slug is the tenant's public handle: two tenants cannot share one.
        builder.HasIndex(tenant => tenant.Slug).IsUnique();
    }
}

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(user => user.Id);

        builder.Property(user => user.TenantId).IsRequired();
        builder.Property(user => user.Email).HasMaxLength(EmailAddress.MaxLength).IsRequired();
        builder.Property(user => user.PasswordHash).HasMaxLength(400).IsRequired();
        builder.Property(user => user.FullName).HasMaxLength(User.FullNameMaxLength).IsRequired();
        builder.Property(user => user.Role).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(user => user.IsActive).IsRequired();

        // Email is unique across the platform, because it is the login handle and an account
        // belongs to exactly one tenant (docs/architecture.md D2).
        builder.HasIndex(user => user.Email).IsUnique();
        builder.HasIndex(user => new { user.TenantId, user.Role });
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");
        builder.HasKey(token => token.Id);

        builder.Property(token => token.TenantId).IsRequired();
        builder.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
        builder.Property(token => token.ExpiresAt).IsRequired();

        // Lookup is by hash only; a plain index would allow two rows for one token.
        builder.HasIndex(token => token.TokenHash).IsUnique();
        builder.HasIndex(token => new { token.UserId, token.ExpiresAt });
    }
}
