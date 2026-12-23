using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Notifiche;

namespace PortPlanner.Services
{
    // DbSet delle notifiche personali destinate ai dipendenti.
    public partial class PortPlannerDbContext
    {
        public DbSet<Notifica> Notifiche { get; set; }
    }
}
