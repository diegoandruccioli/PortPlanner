using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PortPlanner.Domain;

namespace PortPlanner.Services.Assenze
{
    // Il dipendente è obbligatorio e il decisore è facoltativo; le eliminazioni restrittive conservano lo storico.
    public class AssenzaConfigurazione : IEntityTypeConfiguration<Assenza>
    {
        public void Configure(EntityTypeBuilder<Assenza> builder)
        {
            builder
                .HasOne(a => a.Dipendente)
                .WithMany()
                .HasForeignKey(a => a.DipendenteId)
                .OnDelete(DeleteBehavior.Restrict);

            builder
                .HasOne(a => a.Decisore)
                .WithMany()
                .HasForeignKey(a => a.DecisoreId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
