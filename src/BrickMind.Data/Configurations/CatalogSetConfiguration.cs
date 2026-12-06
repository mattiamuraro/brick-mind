using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrickMind.Data.Configurations;

internal sealed class CatalogSetConfiguration : IEntityTypeConfiguration<CatalogSet>
{
    public void Configure(EntityTypeBuilder<CatalogSet> builder)
    {
        builder.ToTable("Sets", Schemas.Catalog);
        builder.HasKey(s => s.SetNumber);

        builder.Property(s => s.SetNumber).HasMaxLength(CatalogSet.SetNumberMaxLength);
        builder.Property(s => s.Name).HasMaxLength(CatalogSet.NameMaxLength).IsRequired();
        builder.Property(s => s.ImageUrl).HasMaxLength(CatalogSet.UrlMaxLength);
        builder.Property(s => s.LastSyncedUtc)
            .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

        builder.HasMany(s => s.Images)
            .WithOne()
            .HasForeignKey(i => i.SetNumber)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Images).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(s => s.Parts)
            .WithOne()
            .HasForeignKey(p => p.SetNumber)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Parts).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Indici a supporto dei filtri della lista.
        builder.HasIndex(s => s.Name);
        builder.HasIndex(s => s.NumParts);
    }
}

internal sealed class CatalogSetImageConfiguration : IEntityTypeConfiguration<CatalogSetImage>
{
    public void Configure(EntityTypeBuilder<CatalogSetImage> builder)
    {
        builder.ToTable("SetImages", Schemas.Catalog);
        builder.Property(i => i.SetNumber).HasMaxLength(CatalogSet.SetNumberMaxLength);
        builder.Property(i => i.Url).HasMaxLength(CatalogSet.UrlMaxLength).IsRequired();
    }
}

internal sealed class CatalogSetPartConfiguration : IEntityTypeConfiguration<CatalogSetPart>
{
    public void Configure(EntityTypeBuilder<CatalogSetPart> builder)
    {
        builder.ToTable("SetParts", Schemas.Catalog);
        builder.Property(p => p.SetNumber).HasMaxLength(CatalogSet.SetNumberMaxLength);
        builder.Property(p => p.PartNumber).HasMaxLength(CatalogSetPart.PartNumberMaxLength).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(CatalogSetPart.PartNameMaxLength).IsRequired();
        builder.Property(p => p.ColorName).HasMaxLength(CatalogSetPart.ColorNameMaxLength).IsRequired();
        builder.Property(p => p.ColorRgb).HasMaxLength(CatalogSetPart.ColorRgbLength).IsFixedLength();
        builder.Property(p => p.ImageUrl).HasMaxLength(CatalogSet.UrlMaxLength);
    }
}
