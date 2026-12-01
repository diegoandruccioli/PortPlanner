using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;

namespace PortPlanner.Services
{
    public partial class PortPlannerDbContext
    {
        public DbSet<Richiesta> Richieste { get; set; }
    }
}
