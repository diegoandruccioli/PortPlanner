using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PortPlanner.Domain;

namespace PortPlanner.Services.Disponibilita
{
    // Configura relazioni e unicità delle disponibilità giornaliere.
    public class DisponibilitaGiornoConfigurazione : IEntityTypeConfiguration<DisponibilitaGiorno>
    {
        public void Configure(EntityTypeBuilder<DisponibilitaGiorno> builder)
        {
            builder.HasIndex(d => new { d.DipendenteId, d.Data }).IsUnique();
            builder
                .HasOne(d => d.Dipendente)
                .WithMany()
                .HasForeignKey(d => d.DipendenteId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    // Configura relazioni e unicità delle preferenze di slot.
    public class PreferenzaSlotConfigurazione : IEntityTypeConfiguration<PreferenzaSlot>
    {
        public void Configure(EntityTypeBuilder<PreferenzaSlot> builder)
        {
            builder.HasIndex(p => new { p.DipendenteId, p.Slot }).IsUnique();
            builder
                .HasOne(p => p.Dipendente)
                .WithMany()
                .HasForeignKey(p => p.DipendenteId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
