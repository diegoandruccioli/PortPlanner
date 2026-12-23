using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Services
{
    // DbSet delle disponibilità giornaliere e delle preferenze di slot.
    public partial class PortPlannerDbContext
    {
        public DbSet<DisponibilitaGiorno> DisponibilitaGiorni { get; set; }
        public DbSet<PreferenzaSlot> PreferenzeSlot { get; set; }
    }
}
