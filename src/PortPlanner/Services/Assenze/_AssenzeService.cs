using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Assenze
{
    public partial class AssenzeService
    {
        private readonly PortPlannerDbContext _dbContext;

        public AssenzeService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }
    }
}
