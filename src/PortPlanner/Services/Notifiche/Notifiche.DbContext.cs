using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;

namespace PortPlanner.Services
{
    // DbSet delle notifiche personali destinate ai dipendenti.
    public partial class PortPlannerDbContext
    {
        public DbSet<Notifica> Notifiche { get; set; }
    }
}
