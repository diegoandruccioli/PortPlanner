using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Pagina 2.1: le persone del team in uno slot.
    public partial class GestioneSlotController : SupervisoreBaseController
    {
        private readonly PianificazioneService _pianificazione;

        public GestioneSlotController(PianificazioneService pianificazione)
        {
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid barcaId, DateOnly data, Slot slot, string da)
        {
            var dettaglio = await _pianificazione.Query(new GestioneSlotQuery { BarcaId = barcaId, Data = data, Slot = slot });
            if (dettaglio == null)
                return NotFound();

            // Senza un team non c'è niente da comporre: si torna al giorno.
            if (dettaglio.TeamId == null)
                return RedirectToAction(await MVC.Supervisore.DettaglioGiorno.Index(barcaId, data, Provenienza.Leggi(da)));

            var model = new GestioneSlotViewModel();
            model.SetSlot(dettaglio);
            return View(model);
        }

        // Il pezzo di pagina che riempie il pannello laterale.
        [HttpGet]
        public virtual async Task<IActionResult> Candidati(Guid barcaId, DateOnly data, Slot slot, Ruolo ruolo, bool sostituzione, bool altriTeam)
        {
            var pagina = await _pianificazione.Query(new GestioneSlotQuery { BarcaId = barcaId, Data = data, Slot = slot });
            var candidati = await _pianificazione.Query(new CandidatiSlotQuery
            {
                BarcaId = barcaId,
                Data = data,
                Slot = slot,
                Ruolo = ruolo,
                Istante = Orologio.Adesso
            });
            if (candidati == null)
                return NotFound();

            return PartialView("_Candidati", new CandidatiViewModel
            {
                TeamNome = pagina.TeamNome,
                Ruolo = ruolo,
                Sostituzione = sostituzione,
                AltriTeam = altriTeam,
                Candidati = candidati
            });
        }

        [HttpPost]
        public virtual Task<IActionResult> Aggiungi([FromBody] AggiungiPersonaViewModel model)
        {
            var cmd = model?.ToAggiungiPersonaCommand();
            return Esegui(cmd, () => HandleConNotifiche(() => _pianificazione.Handle(cmd)));
        }

        [HttpPost]
        public virtual Task<IActionResult> Sostituisci([FromBody] SostituisciPersonaViewModel model)
        {
            var cmd = model?.ToSostituisciPersonaCommand();
            return Esegui(cmd, () => HandleConNotifiche(() => _pianificazione.Handle(cmd)));
        }

        [HttpPost]
        public virtual Task<IActionResult> Rimuovi([FromBody] RimuoviPersonaViewModel model)
        {
            var cmd = model?.ToRimuoviPersonaCommand();
            return Esegui(cmd, () => HandleConNotifiche(() => _pianificazione.Handle(cmd)));
        }

        [HttpPost]
        public virtual Task<IActionResult> Annulla([FromBody] AnnullaPersonaCommand cmd) =>
            Esegui(cmd, () => HandleConNotifiche(() => _pianificazione.Handle(cmd)));

        private async Task<EsitoPersonaDTO> HandleConNotifiche(Func<Task<EsitoPersonaDTO>> comando)
        {
            var esito = await comando();
            await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
            return esito;
        }
    }
}
