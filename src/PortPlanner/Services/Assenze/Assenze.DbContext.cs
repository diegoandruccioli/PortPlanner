using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Services
{
    public partial class PortPlannerDbContext
    {
        public DbSet<Assenza> Assenze { get; set; }
    }
}
