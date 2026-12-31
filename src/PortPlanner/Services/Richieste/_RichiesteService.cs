using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Richieste
{
    public partial class RichiesteService
    {
        private readonly PortPlannerDbContext _dbContext;

        public RichiesteService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }
    }
}
