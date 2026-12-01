namespace PortPlanner.Services.GestioneTeam
{
    public partial class TeamService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly TeamMutationGate _mutationGate;

        public TeamService(PortPlannerDbContext dbContext, TeamMutationGate mutationGate = null)
        {
            _dbContext = dbContext;
            _mutationGate = mutationGate ?? TeamMutationGate.Shared;
        }
    }
}
