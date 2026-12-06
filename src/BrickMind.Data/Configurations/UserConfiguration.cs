using BrickMind.Data.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrickMind.Data.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");

        builder.Property(u => u.DisplayName)
            .HasMaxLength(User.DisplayNameMaxLength)
            .IsRequired();

        // SQL Server non memorizza il DateTimeKind: in lettura lo marchiamo come UTC
        // cosÃ¬ la serializzazione JSON include la "Z".
        builder.Property(u => u.CreatedAtUtc)
            .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
            .IsRequired();
    }
}
