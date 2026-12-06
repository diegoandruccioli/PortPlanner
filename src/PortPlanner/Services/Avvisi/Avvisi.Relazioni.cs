using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PortPlanner.Domain;

namespace PortPlanner.Services.Avvisi
{
    // Configura il destinatario e i limiti dei campi di un avviso.
    public class AvvisoConfigurazione : IEntityTypeConfiguration<Avviso>
    {
        public void Configure(EntityTypeBuilder<Avviso> builder)
        {
            builder.Property(a => a.Titolo).IsRequired().HasMaxLength(120);
            builder.Property(a => a.Dettaglio).HasMaxLength(500);
            builder.Property(a => a.Mittente).HasMaxLength(80);
            builder.Property(a => a.Link);

            builder
                .HasOne(a => a.Capogruppo)
                .WithMany()
                .HasForeignKey(a => a.CapogruppoId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
