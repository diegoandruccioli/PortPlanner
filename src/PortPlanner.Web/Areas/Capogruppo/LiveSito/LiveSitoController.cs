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
            if (Identita.TeamId is not Guid team || Identita.DipendenteId is not Guid capo)
                return Forbid();

            var istante = Orologio.Adesso;
            var oggi = Orologio.OggiAl(istante);
            var live = await _pianificazione.Query(new LiveSitoQuery
            {
                SitoId = sitoId,
                Data = oggi,
                Istante = istante,
                TeamCheConsulta = team
            });
            if (live == null)
                return NotFound();

            Guid? gestita = live.BarcaId.HasValue
                ? await _pianificazione.Query(new BarcaGestitaAlSitoQuery
                {
                    SitoId = sitoId,
                    TeamId = team,
                    CapogruppoId = capo,
                    Oggi = oggi
                })
                : null;
            var model = await HomeController.CreaModello(_pianificazione, Url, team);
            model.LiveSito = new LiveSitoViewModel
            {
                Live = live,
                IlTuoTeam = live.Turno?.Team.Id == team,
                BarcaDaPianificare = gestita == live.BarcaId ? gestita : null
            };
            return View("~/Areas/Capogruppo/Home/Index.cshtml", model);
        }
    }
}
