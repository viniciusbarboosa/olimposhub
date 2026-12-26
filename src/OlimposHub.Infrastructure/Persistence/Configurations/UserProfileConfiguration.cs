using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OlimposHub.Domain.Entities;

namespace OlimposHub.Infrastructure.Persistence.Configurations;

public class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> builder)
    {
        builder.ToTable("user_profiles");

        builder.HasKey(u => u.Id);

        builder.Property(u => u.ExternalSubjectId).HasMaxLength(100).IsRequired();
        builder.HasIndex(u => u.ExternalSubjectId).IsUnique();

        builder.Property(u => u.GitHubUsername).HasColumnName("github_username").HasMaxLength(100).IsRequired();
        builder.Property(u => u.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(u => u.Email).HasMaxLength(320).IsRequired();
        builder.HasIndex(u => u.Email);
        builder.Property(u => u.AvatarUrl).HasMaxLength(500);

        // Persiste o enum como texto ("User"/"Admin") para ficar legível no banco.
        builder.Property(u => u.Role).HasConversion<string>().HasMaxLength(20).IsRequired();

        builder.Property(u => u.CreatedAt).IsRequired();
        // Lista do /admin (mais novos primeiro, keyset) e "novos nos últimos 7 dias".
        builder.HasIndex(u => new { u.CreatedAt, u.Id });
        builder.Property(u => u.UpdatedAt).IsRequired();
    }
}
