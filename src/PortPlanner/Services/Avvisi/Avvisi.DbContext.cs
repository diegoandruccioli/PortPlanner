using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;

namespace PortPlanner.Services
{
    // DbSet degli avvisi informativi destinati ai capigruppo.
    public partial class PortPlannerDbContext
    {
        public DbSet<Avviso> Avvisi { get; set; }
    }
}
