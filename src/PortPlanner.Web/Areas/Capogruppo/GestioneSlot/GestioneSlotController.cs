using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Pagina 2.1 del capogruppo: le persone del proprio team in uno slot.
    public partial class GestioneSlotController : CapogruppoBaseController
    {
        private readonly PianificazioneService _pianificazione;

        public GestioneSlotController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        // Si apre solo lo slot in cui lavora il team di chi è collegato: tutto il resto non esiste.
        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid barcaId, DateOnly data, Slot? slot)
        {
            // Il capogruppo è sempre un membro del suo team.
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            // Un parametro scritto male o mancante non deve diventare il primo slot.
            if (!ModelState.IsValid || slot == null)
                return NotFound();

            var dettaglio = await _pianificazione.Query(new GestioneSlotQuery
            {
                BarcaId = barcaId,
                Data = data,
                Slot = slot.Value,
                DatiRidottiPerEsterni = true
            });
            if (dettaglio == null || dettaglio.TeamId != teamId || dettaglio.TeamArchiviato)
                return NotFound();

            return View(dettaglio);
        }
    }
}
