namespace PortPlanner.Services.Pianificazione
{
    // Siti, barche e turni: quello che serve alle schermate di pianificazione.
    public partial class PianificazioneService
    {
        PortPlannerDbContext _dbContext;
        private readonly PortPlanner.Services.GestioneTeam.TeamMutationGate _mutationGate;

        public PianificazioneService(PortPlannerDbContext dbContext,
            PortPlanner.Services.GestioneTeam.TeamMutationGate mutationGate = null)
        {
            _dbContext = dbContext;
            _mutationGate = mutationGate ?? PortPlanner.Services.GestioneTeam.TeamMutationGate.Shared;
        }
    }
}
