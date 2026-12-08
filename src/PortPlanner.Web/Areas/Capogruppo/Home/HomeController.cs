using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public partial class HomeController : CapogruppoBaseController
    {
        private const int GiorniDellaGriglia = 7;

        private readonly PianificazioneService _pianificazione;

        public HomeController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index()
        {
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            return View(await CreaModello(teamId));
        }

        [HttpGet]
        public virtual async Task<IActionResult> Dati()
        {
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            return Content((await CreaModello(teamId)).ToJson(), "application/json");
        }

        private async Task<IndexViewModel> CreaModello(Guid teamId)
        {
            var istante = Orologio.Adesso;
            var home = await _pianificazione.Query(new HomeCapogruppoQuery
            {
                TeamId = teamId,
                Istante = istante,
                Oggi = Orologio.OggiAl(istante),
                Giorni = GiorniDellaGriglia
            });

            var modello = IndexViewModel.Crea(home, new IndirizziHome(
                sitoId => Url.Action("Index", "LiveSito", new { area = "Capogruppo", sitoId }),
                barcaId => Url.Action("Index", "GestioneBarca", new { area = "Capogruppo", barcaId }),
                (barcaId, data, slot) => Url.Action("Index", "GestioneSlot",
                    new { area = "Capogruppo", barcaId, data = data.PerIndirizzo(), slot })));
            modello.UrlDati = Url.Action("Dati", "Home", new { area = "Capogruppo" });
            return modello;
        }
    }
}
