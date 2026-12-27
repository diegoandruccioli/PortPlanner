using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Pagina 2.0: un giorno di una barca, slot per slot.
    public partial class DettaglioGiornoController : SupervisoreBaseController
    {
        private readonly PianificazioneService _pianificazione;

        public DettaglioGiornoController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid barcaId, DateOnly data, string da)
        {
            var dettaglio = await _pianificazione.Query(new DettaglioGiornoQuery { BarcaId = barcaId, Data = data, Istante = Orologio.Adesso });
            if (dettaglio == null)
                return NotFound();

            var model = new DettaglioGiornoViewModel();
            model.SetDettaglio(dettaglio);
            return View(model);
        }

        [HttpPost]
        public virtual Task<IActionResult> Assegna([FromBody] AssegnaTeamViewModel model)
        {
            var cmd = model?.ToAssegnaTeamCommand();
            return Esegui(cmd, () => HandleConNotifiche(() => _pianificazione.AssegnaTeamConAvviso(cmd)));
        }

        [HttpPost]
        public virtual Task<IActionResult> Rimuovi([FromBody] SlotViewModel model)
        {
            var cmd = model?.ToRimuoviTeamCommand();
            return Esegui(cmd, () => HandleConNotifiche(() => _pianificazione.Handle(cmd)));
        }

        [HttpPost]
        public virtual Task<IActionResult> Blocca([FromBody] SlotViewModel model)
        {
            var cmd = model?.ToBloccaSlotCommand();
            return Esegui(cmd, () => HandleConNotifiche(() => _pianificazione.BloccaSlotConAvviso(cmd)));
        }

        [HttpPost]
        public virtual Task<IActionResult> Sblocca([FromBody] SlotViewModel model)
        {
            var cmd = model?.ToSbloccaSlotCommand();
            return Esegui(cmd, () => _pianificazione.Handle(cmd));
        }

        [HttpPost]
        public virtual Task<IActionResult> Ripristina([FromBody] RipristinaSlotCommand cmd) =>
            Esegui(cmd, () => HandleConNotifiche(() => _pianificazione.Handle(cmd)));

        private async Task<EsitoSlotDTO> HandleConNotifiche(Func<Task<EsitoSlotDTO>> comando)
        {
            var esito = await comando();
            await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
            return esito;
        }
    }
}
