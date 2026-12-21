using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.WebUtilities;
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
            string Dettaglio(IActionResult azione) =>
                QueryHelpers.AddQueryString(Url.Action(azione), new Dictionary<string, string>
                {
                    [Provenienza.Parametro] = Provenienza.Pianificazione,
                    [PianificazioneViewModel.ParametroPeriodo] = inizio.PerIndirizzo()
                });

            return View(PianificazioneViewModel.Crea(pianificazione, oggi, Identita.TeamNome, new IndirizziPianificazione(
                (barcaId, data, slot) => Dettaglio(MVC.Capogruppo.GestioneSlot.Index(barcaId, data, slot, null)
                    .Result.AddRouteValue("data", data.PerIndirizzo())),
                barcaId => Dettaglio(MVC.Capogruppo.GestioneBarca.Index(barcaId).Result),
                data => Url.Action(MVC.Capogruppo.Pianificazione.Index(data.PerIndirizzo())))));
        }
    }
}
