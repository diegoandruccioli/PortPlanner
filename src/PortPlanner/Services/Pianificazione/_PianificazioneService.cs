using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Pianificazione
{
    // Siti, barche e turni: quello che serve alle schermate di pianificazione.
    public partial class PianificazioneService
    {
        PortPlannerDbContext _dbContext;
        ValidazioneService _validazione;
        AvvisiService _avvisi;

        public PianificazioneService(PortPlannerDbContext dbContext, ValidazioneService validazione,
            AvvisiService avvisi)
        {
            _dbContext = dbContext;
            _validazione = validazione;
            _avvisi = avvisi;
        }
    }
}
