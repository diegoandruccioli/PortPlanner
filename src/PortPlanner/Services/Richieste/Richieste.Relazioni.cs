using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PortPlanner.Domain;

namespace PortPlanner.Services.Richieste
{
    // Le relazioni restrittive preservano la richiesta come storico delle assegnazioni e delle decisioni.
    public class RichiestaConfigurazione : IEntityTypeConfiguration<Richiesta>
    {
        public void Configure(EntityTypeBuilder<Richiesta> builder)
        {
            builder
                .HasOne(r => r.Dipendente)
                .WithMany()
                .HasForeignKey(r => r.DipendenteId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne(r => r.Barca)
                .WithMany()
                .HasForeignKey(r => r.BarcaId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne(r => r.TeamRichiedente)
                .WithMany()
                .HasForeignKey(r => r.TeamRichiedenteId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne(r => r.Richiedente)
                .WithMany()
                .HasForeignKey(r => r.RichiedenteId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne(r => r.Destinatario)
                .WithMany()
                .HasForeignKey(r => r.DestinatarioId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne(r => r.Decisore)
                .WithMany()
                .HasForeignKey(r => r.DecisoreId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne(r => r.AssegnazionePersona)
                .WithOne()
                .HasForeignKey<Richiesta>(r => r.AssegnazionePersonaId)
                .OnDelete(DeleteBehavior.SetNull);
        }
    }
}
