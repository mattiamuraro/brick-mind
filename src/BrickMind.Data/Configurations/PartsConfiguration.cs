using BrickMind.Data.Parts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrickMind.Data.Configurations;

internal sealed class CatalogPartConfiguration : IEntityTypeConfiguration<CatalogPart>
{
    public void Configure(EntityTypeBuilder<CatalogPart> builder)
    {
        builder.ToTable("Parts", Schemas.Catalog);
        builder.HasKey(p => p.PartNumber);

        builder.Property(p => p.PartNumber).HasMaxLength(CatalogPart.PartNumberMaxLength);
        builder.Property(p => p.Name).HasMaxLength(CatalogPart.NameMaxLength).IsRequired();
        builder.Property(p => p.Material).HasMaxLength(CatalogPart.MaterialMaxLength);
        builder.Property(p => p.ImageUrl).HasMaxLength(CatalogPart.UrlMaxLength);
        builder.Property(p => p.BrickLinkNumber).HasMaxLength(CatalogPart.PartNumberMaxLength);
        builder.Property(p => p.WeightGrams).HasPrecision(9, 3);
        builder.Property(p => p.LengthStuds).HasPrecision(9, 3);
        builder.Property(p => p.WidthStuds).HasPrecision(9, 3);
        builder.Property(p => p.HeightBricks).HasPrecision(9, 3);
        builder.Property(p => p.PhysicalDataSyncedUtc)
            .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

        builder.HasOne(p => p.Category)
            .WithMany()
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(p => p.Colors)
            .WithOne()
            .HasForeignKey(c => c.PartNumber)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Colors).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Indici a supporto di filtri e ordinamenti dell'elenco.
        builder.HasIndex(p => p.Name);
        builder.HasIndex(p => p.SetCount);
        builder.HasIndex(p => p.YearTo);
    }
}

internal sealed class CatalogPartColorConfiguration : IEntityTypeConfiguration<CatalogPartColor>
{
    public void Configure(EntityTypeBuilder<CatalogPartColor> builder)
    {
        builder.ToTable("PartColors", Schemas.Catalog);
        builder.HasKey(c => new { c.PartNumber, c.ColorId });

        builder.Property(c => c.PartNumber).HasMaxLength(CatalogPart.PartNumberMaxLength);
        builder.Property(c => c.ImageUrl).HasMaxLength(CatalogPart.UrlMaxLength);
        builder.Property(c => c.ElementIds).HasMaxLength(CatalogPartColor.ElementIdsMaxLength).IsRequired();

        builder.HasOne(c => c.Color)
            .WithMany()
            .HasForeignKey(c => c.ColorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CatalogColorConfiguration : IEntityTypeConfiguration<CatalogColor>
{
    public void Configure(EntityTypeBuilder<CatalogColor> builder)
    {
        builder.ToTable("Colors", Schemas.Catalog);
        builder.HasKey(c => c.Id);

        // Gli id sono quelli di Rebrickable (anche negativi, es. -1 "[Unknown]").
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(CatalogColor.NameMaxLength).IsRequired();
        builder.Property(c => c.Rgb).HasMaxLength(CatalogColor.RgbLength).IsFixedLength();
        builder.HasIndex(c => c.Name);
    }
}

internal sealed class CatalogPartCategoryConfiguration : IEntityTypeConfiguration<CatalogPartCategory>
{
    public void Configure(EntityTypeBuilder<CatalogPartCategory> builder)
    {
        builder.ToTable("PartCategories", Schemas.Catalog);
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(CatalogPartCategory.NameMaxLength).IsRequired();
    }
}

internal sealed class UserPartConfiguration : IEntityTypeConfiguration<UserPart>
{
    public void Configure(EntityTypeBuilder<UserPart> builder)
    {
        builder.ToTable("UserParts", Schemas.Collection);

        builder.Property(p => p.PartNumber).HasMaxLength(CatalogPart.PartNumberMaxLength);
        builder.Property(p => p.UpdatedAtUtc)
            .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

        builder.HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // L'importazione non cancella mai pezzi o colori: il vincolo protegge i pezzi sfusi degli utenti.
        builder.HasOne(p => p.PartColor)
            .WithMany()
            .HasForeignKey(p => new { p.PartNumber, p.ColorId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.UserId, p.PartNumber, p.ColorId }).IsUnique();
    }
}

internal sealed class PartsImportStateConfiguration : IEntityTypeConfiguration<PartsImportState>
{
    public void Configure(EntityTypeBuilder<PartsImportState> builder)
    {
        builder.ToTable("PartsImport", Schemas.Catalog);
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.SourceSignature).HasMaxLength(PartsImportState.SignatureMaxLength);
        builder.Property(s => s.LastError).HasMaxLength(PartsImportState.ErrorMaxLength);

        builder.Property(s => s.LeaseUntilUtc).HasConversion(v => v, v => AsUtc(v));
        builder.Property(s => s.LastCheckedUtc).HasConversion(v => v, v => AsUtc(v));
        builder.Property(s => s.LastImportedUtc).HasConversion(v => v, v => AsUtc(v));
        builder.Property(s => s.LastErrorUtc).HasConversion(v => v, v => AsUtc(v));

        // La riga unica esiste sempre: il lease si acquisisce con un UPDATE condizionale.
        builder.HasData(new { Id = PartsImportState.SingletonId, PartCount = 0, ColorCount = 0 });
    }

    private static DateTime? AsUtc(DateTime? value) =>
        value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : value;
}
