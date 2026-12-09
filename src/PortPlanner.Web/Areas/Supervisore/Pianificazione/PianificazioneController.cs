using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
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
                (barcaId, data) => Url.PaginaSupervisore("DettaglioGiorno", new()
                {
                    ["barcaId"] = barcaId.ToString(),
                    ["data"] = data.PerIndirizzo(),
                    [Provenienza.Parametro] = Provenienza.Pianificazione
                }),
                barcaId => Url.PaginaSupervisore("GestioneBarca", new()
                {
                    ["barcaId"] = barcaId.ToString(),
                    [Provenienza.Parametro] = Provenienza.Pianificazione,
                    [PeriodoPianificazione.ParametroPeriodo] = inizio.PerIndirizzo()
                })));
        }
    }
}
