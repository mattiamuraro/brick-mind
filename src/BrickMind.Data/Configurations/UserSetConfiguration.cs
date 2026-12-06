using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrickMind.Data.Configurations;

internal sealed class UserSetConfiguration : IEntityTypeConfiguration<UserSet>
{
    public void Configure(EntityTypeBuilder<UserSet> builder)
    {
        builder.ToTable("UserSets", Schemas.Collection);

        builder.Property(s => s.SetNumber).HasMaxLength(CatalogSet.SetNumberMaxLength);
        builder.Property(s => s.Notes).HasMaxLength(UserSet.NotesMaxLength);
        builder.Property(s => s.CreatedAtUtc)
            .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        builder.Property(s => s.UpdatedAtUtc)
            .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

        builder.HasOne(s => s.User)
            .WithMany()
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // Il catalogo non va mai cancellato se un utente lo ha in collezione.
        builder.HasOne(s => s.Set)
            .WithMany()
            .HasForeignKey(s => s.SetNumber)
            .OnDelete(DeleteBehavior.Restrict);

        // Un set compare una sola volta per utente: le copie multiple sono gestite da Quantity.
        builder.HasIndex(s => new { s.UserId, s.SetNumber }).IsUnique();
    }
}
