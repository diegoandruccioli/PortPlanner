using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class HomeController : SupervisoreBaseController
    {
        // La vista più lunga: quella a 7 giorni ne usa i primi.
        private const int GiorniDellaGriglia = 31;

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
            var oggi = DateOnly.FromDateTime(DateTime.Today);
            var griglia = await _pianificazione.Query(new GrigliaQuery { Da = oggi, Giorni = GiorniDellaGriglia });

            var model = new IndexViewModel { UrlDati = Url.Action("Dati", "Home", new { area = "Supervisore" }) };
            model.SetGriglia(griglia, oggi,
                (barcaId, data) => Indirizzo("DettaglioGiorno", new()
                {
                    ["barcaId"] = barcaId.ToString(),
                    ["data"] = data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                }),
                barcaId => Indirizzo("GestioneBarca", new() { ["barcaId"] = barcaId.ToString() }),
                sitoId => Indirizzo("LiveSito", new() { ["sitoId"] = sitoId.ToString() }));

            return model;
        }

        private string Indirizzo(string controller, Dictionary<string, string> parametri) =>
            QueryHelpers.AddQueryString(Url.Action("Index", controller, new { area = "Supervisore" }), parametri);
    }
}
