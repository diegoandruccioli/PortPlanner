using PortPlanner.Services.Assenze;

namespace PortPlanner.Services.GestioneTeam
{
    public partial class TeamService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly TeamMutationGate _mutationGate;
        private readonly AssenzeService _assenze;

        public TeamService(PortPlannerDbContext dbContext, TeamMutationGate mutationGate = null, AssenzeService assenze = null)
        {
            _dbContext = dbContext;
            _mutationGate = mutationGate ?? TeamMutationGate.Shared;
            _assenze = assenze ?? new AssenzeService(dbContext);
        }
    }
}
