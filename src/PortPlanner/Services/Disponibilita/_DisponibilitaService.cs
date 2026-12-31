using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Disponibilita
{
    public partial class DisponibilitaService
    {
        private readonly PortPlannerDbContext _dbContext;

        public DisponibilitaService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }
    }
}
