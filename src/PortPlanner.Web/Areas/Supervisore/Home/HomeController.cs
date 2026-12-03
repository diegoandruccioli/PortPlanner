using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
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
            return View(await CreaModello());
        }

        // Gli stessi dati della pagina, per aggiornarla senza ricaricarla.
        [HttpGet]
        public virtual async Task<IActionResult> Dati()
        {
            return Content((await CreaModello()).ToJson(), "application/json");
        }

        private async Task<IndexViewModel> CreaModello()
        {
            var oggi = Orologio.Oggi;
            var griglia = await _pianificazione.Query(new GrigliaQuery { Da = oggi, Giorni = GiorniDellaGriglia });

            var model = new IndexViewModel { UrlDati = Url.Action("Dati", "Home", new { area = "Supervisore" }) };
            model.SetGriglia(griglia, oggi,
                (barcaId, data) => Url.PaginaSupervisore("DettaglioGiorno", new()
                {
                    ["barcaId"] = barcaId.ToString(),
                    ["data"] = data.PerIndirizzo()
                }),
                barcaId => Url.PaginaSupervisore("GestioneBarca", new() { ["barcaId"] = barcaId.ToString() }),
                sitoId => Url.PaginaSupervisore("LiveSito", new() { ["sitoId"] = sitoId.ToString() }));

            return model;
        }
    }
}
