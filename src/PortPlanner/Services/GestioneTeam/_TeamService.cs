using PortPlanner.Services.Turni;

namespace PortPlanner.Services.GestioneTeam
{
    public partial class TeamService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly TurniService _turni;

        public TeamService(PortPlannerDbContext dbContext, TurniService turni = null)
        {
            _dbContext = dbContext;
            _turni = turni ?? new TurniService(dbContext);
        }
    }
}
