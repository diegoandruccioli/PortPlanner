using PortPlanner.Services;

namespace PortPlanner.Services.Turni
{
    // Servizio per consultare i turni personali del dipendente.
    public partial class TurniService
    {
        private readonly PortPlannerDbContext _dbContext;

        public TurniService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }
    }
}
