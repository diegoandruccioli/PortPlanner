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
            var dettaglio = await _pianificazione.Query(new DettaglioGiornoQuery { BarcaId = barcaId, Data = data });
            if (dettaglio == null)
                return NotFound();

            return View(dettaglio);
        }
    }
}
