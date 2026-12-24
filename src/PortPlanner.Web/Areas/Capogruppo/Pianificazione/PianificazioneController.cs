using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public partial class PianificazioneController : CapogruppoBaseController
    {
        private readonly PianificazioneService _pianificazione;

        public PianificazioneController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        // Il periodo parte da "dal" (aaaa-mm-gg), anche nel passato; senza o con un valore non valido parte da oggi.
        [HttpGet]
        public virtual async Task<IActionResult> Index(string dal)
        {
            // Il capogruppo è sempre un membro del suo team.
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            var oggi = Orologio.Oggi;
            var inizio = PianificazioneViewModel.Inizio(dal, oggi);

            var pianificazione = await _pianificazione.Query(new PianificazioneCapogruppoQuery
            {
                TeamId = teamId,
                Da = inizio,
                Giorni = GrigliaViewModel.GiorniPianificazione,
                Istante = Orologio.Adesso,
                ConAnomalie = true
            });

            // Le pagine di dettaglio ricordano da dove si arriva e quale periodo si guardava.
            var periodo = inizio.PerIndirizzo();

            return View(PianificazioneViewModel.Crea(pianificazione, oggi, Identita.TeamNome, new IndirizziPianificazione
            {
                Slot = (barcaId, data, slot) =>
                    Url.Action(MVC.Capogruppo.GestioneSlot.Index(
                        barcaId, data, slot, Provenienza.Pianificazione, periodo)),
                Barca = barcaId =>
                    Url.Action(MVC.Capogruppo.GestioneBarca.Index(barcaId, Provenienza.Pianificazione, periodo)),
                Periodo = data => Url.Action(MVC.Capogruppo.Pianificazione.Index(data.PerIndirizzo()))
            }));
        }
    }
}
