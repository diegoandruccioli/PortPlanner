using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;
using PeriodoPianificazione = PortPlanner.Web.Areas.Capogruppo.PianificazioneViewModel;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class PianificazioneController : SupervisoreBaseController
    {
        private readonly PianificazioneService _pianificazione;

        public PianificazioneController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(string dal)
        {
            var oggi = Orologio.Oggi;
            var inizio = PeriodoPianificazione.Inizio(dal, oggi);
            var griglia = await _pianificazione.Query(new GrigliaQuery { Da = inizio, Giorni = GrigliaViewModel.GiorniPianificazione, ConAnomalie = true });

            return View(PianificazioneViewModel.Crea(griglia, oggi,
                (barcaId, data) => Url.Action(MVC.Supervisore.DettaglioGiorno.Index(barcaId, data, Provenienza.Pianificazione)),
                barcaId => Url.Action(MVC.Supervisore.GestioneBarca.Index(barcaId, Provenienza.Pianificazione, inizio.PerIndirizzo()))));
        }
    }
}
