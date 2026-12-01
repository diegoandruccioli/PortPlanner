using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Pagina 2.0: un giorno di una barca, slot per slot.
    public partial class DettaglioGiornoController : SupervisoreBaseController
    {
        private readonly PianificazioneService _pianificazione;

        public DettaglioGiornoController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid barcaId, DateOnly data)
        {
            var dettaglio = await _pianificazione.Query(new DettaglioGiornoQuery { BarcaId = barcaId, Data = data, Istante = DateTimeOffset.Now });
            if (dettaglio == null)
                return NotFound();

            return View(dettaglio);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Assegna([FromBody] AssegnaTeamCommand cmd) =>
            Esegui(cmd, () => _pianificazione.AssegnaTeamConAvviso(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Rimuovi([FromBody] RimuoviTeamCommand cmd) =>
            Esegui(cmd, () => _pianificazione.Handle(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Blocca([FromBody] BloccaSlotCommand cmd) =>
            Esegui(cmd, () => _pianificazione.BloccaSlotConAvviso(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Sblocca([FromBody] SbloccaSlotCommand cmd) =>
            Esegui(cmd, () => _pianificazione.Handle(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Ripristina([FromBody] RipristinaSlotCommand cmd) =>
            Esegui(cmd, () => _pianificazione.Handle(cmd));

        // La data e l'ora le decide il server, non il browser.
        private async Task<IActionResult> Esegui(ComandoSlot cmd, Func<Task<EsitoSlotDTO>> comando)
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
