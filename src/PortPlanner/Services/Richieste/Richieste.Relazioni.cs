using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PortPlanner.Domain;

namespace PortPlanner.Services.Richieste
{
    public class RichiestaConfigurazione : IEntityTypeConfiguration<Richiesta>
    {
        public void Configure(EntityTypeBuilder<Richiesta> builder)
        {
            builder.HasOne(r => r.Dipendente)
                .WithMany()
                .HasForeignKey(r => r.DipendenteId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.Barca)
                .WithMany()
                .HasForeignKey(r => r.BarcaId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.TeamRichiedente)
                .WithMany()
                .HasForeignKey(r => r.TeamRichiedenteId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.TeamDestinatario)
                .WithMany()
                .HasForeignKey(r => r.TeamDestinatarioId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.HasOne(r => r.Richiedente)
                .WithMany()
                .HasForeignKey(r => r.RichiedenteId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(r => r.DecisaDa)
                .WithMany()
                .HasForeignKey(r => r.DecisaDaId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.HasIndex(r => new { r.DipendenteId, r.Stato });
            builder.HasIndex(r => new { r.BarcaId, r.Data, r.Slot, r.Stato });
        }
    }
}
