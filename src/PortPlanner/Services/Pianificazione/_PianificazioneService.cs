using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Pianificazione
{
    // Siti, barche e turni: quello che serve alle schermate di pianificazione.
    public partial class PianificazioneService
    {
        PortPlannerDbContext _dbContext;
        ValidazioneService _validazione;
        RichiesteService _richieste;
        AssenzeService _assenze;
        AvvisiService _avvisi;

        public PianificazioneService(PortPlannerDbContext dbContext, ValidazioneService validazione, RichiesteService richieste,
            AssenzeService assenze, AvvisiService avvisi = null)
        {
            _dbContext = dbContext;
            _validazione = validazione;
            _richieste = richieste;
            _assenze = assenze;
            _avvisi = avvisi ?? new AvvisiService(dbContext);
        }
    }
}
