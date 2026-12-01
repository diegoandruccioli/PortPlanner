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
    }
}
