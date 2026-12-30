using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class GestioneBarcaController : SupervisoreBaseController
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
            var barca = await _pianificazione.Query(new GestioneBarcaQuery
            {
                BarcaId = barcaId,
                Istante = Orologio.Adesso
            });
            if (barca == null)
                return NotFound();

            var model = await HomeController.CreaModello(_pianificazione, Url);
            model.GestioneBarca = barca;
            return View("~/Areas/Supervisore/Home/Index.cshtml", model);
        }

        [HttpPost]
        public virtual Task<IActionResult> Anteprima([FromBody] GestioneBarcaViewModel model) =>
            model == null || !ModelState.IsValid ? Task.FromResult<IActionResult>(BadRequest())
                : Esegui(() => _pianificazione.Query(model.ToAnteprimaGestioneBarcaQuery(Orologio.Adesso)));

        [HttpPost]
        public virtual Task<IActionResult> Modifica([FromBody] GestioneBarcaViewModel model) =>
            model == null || !ModelState.IsValid ? Task.FromResult<IActionResult>(BadRequest()) : Esegui(async () =>
            {
                var esito = await _pianificazione.Handle(model.ToGestisciBarcaCommand(Orologio.Adesso));
                var gettone = _annulla.Registra(UtenteId, esito.Annulla);
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
                return new { esito.Barca, esito.Team, esito.Avvisati, gettone };
            });

        [HttpPost]
        public virtual Task<IActionResult> Annulla([FromBody] string gettone)
        {
            if (_annulla.Prendi(gettone, UtenteId) is not AnnullaGestioneBarcaCommand { TeamId: null } comando)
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
