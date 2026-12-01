using System;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Pagina 2.1: le persone del team in uno slot.
    public partial class GestioneSlotController : SupervisoreBaseController
    {
        private readonly PianificazioneService _pianificazione;

        public GestioneSlotController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid barcaId, DateOnly data, Slot slot)
        {
            var dettaglio = await _pianificazione.Query(new GestioneSlotQuery { BarcaId = barcaId, Data = data, Slot = slot });
            if (dettaglio == null)
                return NotFound();

            // Senza un team non c'è niente da comporre: si torna al giorno.
            if (dettaglio.TeamId == null)
                return RedirectToAction("Index", "DettaglioGiorno",
                    new { area = "Supervisore", barcaId, data = data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });

            return View(dettaglio);
        }

        // Il pezzo di pagina che riempie il pannello laterale.
        [HttpGet]
        public virtual async Task<IActionResult> Candidati(Guid barcaId, DateOnly data, Slot slot, Ruolo ruolo, bool sostituzione, bool altriPrima)
        {
            var pagina = await _pianificazione.Query(new GestioneSlotQuery { BarcaId = barcaId, Data = data, Slot = slot });
            var candidati = await _pianificazione.Query(new CandidatiSlotQuery
            {
                BarcaId = barcaId,
                Data = data,
                Slot = slot,
                Ruolo = ruolo,
                Istante = DateTimeOffset.Now
            });
            if (candidati == null)
                return NotFound();

            return PartialView("_Candidati", new CandidatiViewModel
            {
                TeamNome = pagina.TeamNome,
                Ruolo = ruolo,
                Sostituzione = sostituzione,
                AltriPrima = altriPrima,
                Candidati = candidati
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Aggiungi([FromBody] AggiungiPersonaCommand cmd) =>
            Esegui(cmd, () => _pianificazione.Handle(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Sostituisci([FromBody] SostituisciPersonaCommand cmd) =>
            Esegui(cmd, () => _pianificazione.Handle(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Rimuovi([FromBody] RimuoviPersonaCommand cmd) =>
            Esegui(cmd, () => _pianificazione.Handle(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Annulla([FromBody] AnnullaPersonaCommand cmd) =>
            Esegui(cmd, () => _pianificazione.Handle(cmd));

        // La data e l'ora le decide il server, non il browser.
        private async Task<IActionResult> Esegui(ComandoPersona cmd, Func<Task<EsitoPersonaDTO>> comando)
        {
            if (cmd == null)
                return BadRequest(new { errore = "Richiesta non valida." });

            cmd.Oggi = DateOnly.FromDateTime(DateTime.Today);
            cmd.Istante = DateTimeOffset.Now;

            try
            {
                return Json(await comando());
            }
            catch (OperazioneNonConsentitaException ex)
            {
                return BadRequest(new { errore = ex.Message });
            }
        }
    }
}
