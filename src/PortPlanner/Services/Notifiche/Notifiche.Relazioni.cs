using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PortPlanner.Domain;

namespace PortPlanner.Services.Notifiche
{
    // Configura il destinatario e i limiti dei campi di una notifica.
    public class NotificaConfigurazione : IEntityTypeConfiguration<Notifica>
    {
        public void Configure(EntityTypeBuilder<Notifica> builder)
        {
            builder.Property(n => n.Titolo).IsRequired().HasMaxLength(120);
            builder.Property(n => n.Dettaglio).HasMaxLength(500);
            builder.Property(n => n.Link);

            builder
                .HasOne(n => n.Dipendente)
                .WithMany()
                .HasForeignKey(n => n.DipendenteId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
