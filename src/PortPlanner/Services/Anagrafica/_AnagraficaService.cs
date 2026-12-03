using PortPlanner.Services.Validazione;
using PortPlanner.Services.GestioneTeam;

namespace PortPlanner.Services.Anagrafica
{
    public partial class AnagraficaService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly ValidazioneService _validazione;

        public AnagraficaService(PortPlannerDbContext dbContext, ValidazioneService validazione, TeamMutationGate gate = null)
        {
            _dbContext = dbContext;
            _validazione = validazione;
            _gate = gate ?? TeamMutationGate.Shared;
        }
    }
}
