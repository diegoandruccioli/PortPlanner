namespace PortPlanner.Services.GestioneTeam
{
    public partial class TeamService
    {
        private readonly PortPlannerDbContext _dbContext;

        public TeamService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }
    }
}
