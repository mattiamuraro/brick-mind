using BrickMind.Data.Playground;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrickMind.Data.Configurations;

internal sealed class PlaygroundProjectConfiguration : IEntityTypeConfiguration<PlaygroundProject>
{
    public void Configure(EntityTypeBuilder<PlaygroundProject> builder)
    {
        builder.ToTable("Projects", Schemas.Playground);

        builder.Property(p => p.Title).HasMaxLength(PlaygroundProject.TitleMaxLength);
        builder.Property(p => p.CoverColorRgb).HasMaxLength(PlaygroundProject.ColorRgbLength).IsFixedLength();
        builder.Property(p => p.JobError).HasMaxLength(PlaygroundProject.JobErrorMaxLength);
        builder.Property(p => p.JobState).IsConcurrencyToken();
        builder.Property(p => p.JobRequestedAtUtc)
            .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
        builder.Property(p => p.CreatedAtUtc)
            .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        builder.Property(p => p.UpdatedAtUtc)
            .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

        builder.HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(p => p.Messages)
            .WithOne()
            .HasForeignKey(m => m.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Messages).HasField("_messages");

        // Elenco dei progetti: sempre filtrato per utente, di default dal più recente.
        builder.HasIndex(p => new { p.UserId, p.UpdatedAtUtc });

        // Coda dei lavori in background e ripresa di quelli interrotti all'avvio del servizio.
        builder.HasIndex(p => new { p.JobState, p.JobRequestedAtUtc });
    }
}

internal sealed class PlaygroundMessageConfiguration : IEntityTypeConfiguration<PlaygroundMessage>
{
    public void Configure(EntityTypeBuilder<PlaygroundMessage> builder)
    {
        builder.ToTable("Messages", Schemas.Playground);

        // Id assegnato dal dominio: senza questa impostazione EF considererebbe "esistente" (UPDATE)
        // un messaggio nuovo aggiunto alla collezione di un progetto già tracciato.
        builder.Property(m => m.Id).ValueGeneratedNever();

        builder.Property(m => m.Content).HasMaxLength(PlaygroundMessage.ContentMaxLength);
        builder.Property(m => m.CreatedAtUtc)
            .HasConversion(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

        builder.HasIndex(m => new { m.ProjectId, m.Sequence }).IsUnique();
    }
}
