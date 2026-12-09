using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // La Vista Live del sito ha un accesso alla pianificazione della barca in porto.
    public partial class LiveSitoController : CapogruppoBaseController
    {
        private readonly PianificazioneService _pianificazione;

        public LiveSitoController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid sitoId)
        {
            if (Identita.TeamId is Guid team && Identita.DipendenteId is Guid capo)
                ViewData["BarcaGestita"] = await _pianificazione.Query(new BarcaGestitaAlSitoQuery(sitoId, team, capo, Orologio.Oggi));

            return View();
        }
    }
}
