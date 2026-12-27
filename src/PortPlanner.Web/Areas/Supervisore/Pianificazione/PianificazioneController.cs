using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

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
        public virtual async Task<IActionResult> Index(PianificazioneViewModel model)
        {
            var oggi = Orologio.Oggi;
            var query = model.ToGrigliaQuery(oggi);
            var griglia = await _pianificazione.Query(query);

            // La Gestione barca ricorda quale periodo si guardava.
            var periodo = query.Da.PerIndirizzo();

            model.SetGriglia(griglia, oggi,
                (barcaId, data) => Url.Action(MVC.Supervisore.DettaglioGiorno.Index(barcaId, data, Provenienza.Pianificazione)),
                barcaId => Url.Action(MVC.Supervisore.GestioneBarca.Index(barcaId, Provenienza.Pianificazione, periodo)));

            return View(model);
        }
    }
}
