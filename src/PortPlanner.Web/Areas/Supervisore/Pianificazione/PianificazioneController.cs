using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class PianificazioneController : SupervisoreBaseController
    {
        private const int GiorniDellaGriglia = 31;

        private readonly PianificazioneService _pianificazione;

        public PianificazioneController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index()
        {
            var oggi = Orologio.Oggi;
            var griglia = await _pianificazione.Query(new GrigliaQuery { Da = oggi, Giorni = GiorniDellaGriglia, ConAnomalie = true });

            return View(PianificazioneViewModel.Crea(griglia, oggi,
                (barcaId, data) => Indirizzo("DettaglioGiorno", new()
                {
                    ["barcaId"] = barcaId.ToString(),
                    ["data"] = data.PerIndirizzo(),
                    [Provenienza.Parametro] = Provenienza.Pianificazione
                }),
                barcaId => Indirizzo("GestioneBarca", new()
                {
                    ["barcaId"] = barcaId.ToString(),
                    [Provenienza.Parametro] = Provenienza.Pianificazione
                })));
        }

        private string Indirizzo(string controller, Dictionary<string, string> parametri) =>
            QueryHelpers.AddQueryString(Url.Action("Index", controller, new { area = "Supervisore" }), parametri);
    }
}
