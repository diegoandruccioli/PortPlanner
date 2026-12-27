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
        public virtual async Task<IActionResult> Index(PianificazioneViewModel model)
        {
            // Il capogruppo è sempre un membro del suo team.
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            var oggi = Orologio.Oggi;
            var query = model.ToPianificazioneCapogruppoQuery(teamId, oggi, Orologio.Adesso);
            var pianificazione = await _pianificazione.Query(query);

            // Le pagine di dettaglio ricordano da dove si arriva e quale periodo si guardava.
            var periodo = query.Da.PerIndirizzo();

            model.SetPianificazione(pianificazione, oggi, Identita.TeamNome, new IndirizziPianificazione
            {
                Slot = (barcaId, data, slot) =>
                    Url.Action(MVC.Capogruppo.GestioneSlot.Index(
                        barcaId, data, slot, Provenienza.Pianificazione, periodo)),
                Barca = barcaId =>
                    Url.Action(MVC.Capogruppo.GestioneBarca.Index(barcaId, Provenienza.Pianificazione, periodo)),
                Periodo = data => Url.Action(MVC.Capogruppo.Pianificazione.Index()
                    .AddRouteValue(PianificazioneViewModel.ParametroPeriodo, data.PerIndirizzo()))
            });

            return View(model);
        }
    }
}
