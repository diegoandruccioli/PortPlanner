using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Anagrafica
{
    public partial class AnagraficaService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly ValidazioneService _validazione;

        public AnagraficaService(PortPlannerDbContext dbContext, ValidazioneService validazione)
        {
            _dbContext = dbContext;
            _validazione = validazione;
        }
    }
}
