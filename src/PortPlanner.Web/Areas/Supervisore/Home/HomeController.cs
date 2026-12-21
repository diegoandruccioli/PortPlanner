using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class HomeController : SupervisoreBaseController
    {
        // La Home mostra solo la settimana: i 31 giorni sono della Pianificazione.
        private const int GiorniDellaGriglia = 7;

        private readonly PianificazioneService _pianificazione;

        public HomeController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index()
        {
            return View(await CreaModello(_pianificazione, Url));
        }

        // Gli stessi dati della pagina, per aggiornarla senza ricaricarla.
        [HttpGet]
        public virtual async Task<IActionResult> Dati()
        {
            return Content((await CreaModello(_pianificazione, Url)).ToJson(), "application/json");
        }

        internal static async Task<IndexViewModel> CreaModello(PianificazioneService pianificazione, IUrlHelper url)
        {
            var oggi = Orologio.Oggi;
            var griglia = await pianificazione.Query(new GrigliaQuery { Da = oggi, Giorni = GiorniDellaGriglia, ConCapogruppiAssenti = true });

            var model = new IndexViewModel { UrlDati = url.Action(MVC.Supervisore.Home.Dati()) };
            model.SetGriglia(griglia, oggi,
                (barcaId, data) => url.Action(MVC.Supervisore.DettaglioGiorno.Index(barcaId, data)
                    .Result.AddRouteValue("data", data.PerIndirizzo())),
                barcaId => url.Action(MVC.Supervisore.GestioneBarca.Index(barcaId)),
                sitoId => url.Action(MVC.Supervisore.LiveSito.Index(sitoId)));

            return model;
        }
    }
}
