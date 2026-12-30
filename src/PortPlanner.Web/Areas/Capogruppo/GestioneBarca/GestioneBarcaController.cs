using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public partial class GestioneBarcaController : CapogruppoBaseController
    {
        private readonly PianificazioneService _pianificazione;
        private readonly AnnullaSlotStore _annulla;

        public GestioneBarcaController(PianificazioneService pianificazione, AnnullaSlotStore annulla)
        {
            _pianificazione = pianificazione;
            _annulla = annulla;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid barcaId, string da, string dal)
        {
            if (Identita.TeamId is not Guid team || Identita.DipendenteId is not Guid capogruppo)
                return Forbid();

            var barca = await _pianificazione.Query(new GestioneBarcaQuery
            {
                BarcaId = barcaId,
                Istante = Orologio.Adesso,
                TeamId = team,
                CapogruppoId = capogruppo
            });
            if (barca == null)
                return NotFound();

            var model = await HomeController.CreaModello(_pianificazione, Url, team);
            model.GestioneBarca = barca;
            return View("~/Areas/Capogruppo/Home/Index.cshtml", model);
        }

        [HttpPost]
        public virtual Task<IActionResult> Scegli([FromBody] SceltaBarcaViewModel model)
        {
            if (Identita.TeamId is not Guid team || Identita.DipendenteId is not Guid capogruppo)
                return Task.FromResult<IActionResult>(Forbid());

            if (model?.Slot == null || !ModelState.IsValid)
                return Task.FromResult<IActionResult>(BadRequest());

            return Esegui(async () =>
            {
                var istante = Orologio.Adesso;
                var esito = await _pianificazione.Handle(model.ToScegliSlotBarcaCommand(team, capogruppo, istante));
                var gettone = _annulla.Registra(UtenteId, esito.Annulla);
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
                return new { esito.Team, esito.Aggiunto, gettone };
            });
        }

        [HttpPost]
        public virtual Task<IActionResult> Annulla([FromBody] string gettone)
        {
            if (Identita.TeamId is not Guid team || Identita.DipendenteId is not Guid capogruppo)
                return Task.FromResult<IActionResult>(Forbid());

            if (_annulla.Prendi(gettone, UtenteId) is not AnnullaGestioneBarcaCommand comando ||
                comando.TeamId != team || comando.CapogruppoId != capogruppo)
                return Task.FromResult<IActionResult>(BadRequest(new { errore = "Non è più possibile annullare." }));

            return Esegui(async () =>
            {
                var istante = Orologio.Adesso;
                comando.Oggi = Orologio.OggiAl(istante);
                comando.Istante = istante;
                var notifiche = await _pianificazione.Handle(comando);
                await PubblicaNotificheCambiate(notifiche);
                return new { };
            });
        }
    }
}
