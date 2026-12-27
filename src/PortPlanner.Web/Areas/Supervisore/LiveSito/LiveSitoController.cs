using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class LiveSitoController : SupervisoreBaseController
    {
        private readonly PianificazioneService _pianificazione;

        public LiveSitoController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid sitoId)
        {
            var istante = Orologio.Adesso;
            var live = await _pianificazione.Query(new LiveSitoQuery
            {
                SitoId = sitoId,
                Data = Orologio.OggiAl(istante),
                Istante = istante
            });
            if (live == null)
                return NotFound();

            var model = await HomeController.CreaModello(_pianificazione, Url);
            model.LiveSito = new LiveSitoViewModel { Live = live };
            return View("~/Areas/Supervisore/Home/Index.cshtml", model);
        }
    }
}
