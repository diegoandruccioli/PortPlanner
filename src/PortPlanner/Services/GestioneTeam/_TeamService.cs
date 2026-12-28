using PortPlanner.Services.Assenze;
using PortPlanner.Services.Turni;

namespace PortPlanner.Services.GestioneTeam
{
    public partial class TeamService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly AssenzeService _assenze;
        private readonly TurniService _turni;

        public TeamService(PortPlannerDbContext dbContext, AssenzeService assenze = null,
            TurniService turni = null)
        {
            _dbContext = dbContext;
            _assenze = assenze ?? new AssenzeService(dbContext);
            _turni = turni ?? new TurniService(dbContext);
        }
    }
}
