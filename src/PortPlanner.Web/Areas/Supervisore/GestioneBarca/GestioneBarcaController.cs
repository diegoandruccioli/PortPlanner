using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class GestioneBarcaController : SupervisoreBaseController
    {
        private readonly PianificazioneService _pianificazione;
        private readonly AnnullaSlotStore _annulla;
        private Guid UtenteId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier));

        public GestioneBarcaController(PianificazioneService pianificazione, AnnullaSlotStore annulla)
        {
            _pianificazione = pianificazione;
            _annulla = annulla;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid barcaId)
        {
            var barca = await _pianificazione.Query(new GestioneBarcaQuery(barcaId, Orologio.Adesso));
            if (barca == null)
                return NotFound();

            ViewData["GestioneBarca"] = barca;
            return View("~/Areas/Supervisore/Home/Index.cshtml", await HomeController.CreaModello(_pianificazione, Url));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Anteprima([FromBody] DatiGestioneBarca dati) =>
            dati == null || !ModelState.IsValid ? Task.FromResult<IActionResult>(BadRequest())
                : Esegui(() => _pianificazione.Query(Comando(dati)));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Modifica([FromBody] DatiGestioneBarca dati) =>
            dati == null || !ModelState.IsValid ? Task.FromResult<IActionResult>(BadRequest()) : Esegui(async () =>
            {
                var esito = await _pianificazione.Handle(Comando(dati));
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
                var gettone = _annulla.Registra(UtenteId, esito.Annulla);
                return new { esito.Barca, esito.Team, esito.Avvisati, gettone };
            });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Annulla([FromBody] string gettone)
        {
            if (_annulla.Prendi(gettone, UtenteId) is not AnnullaGestioneBarcaDTO { TeamId: null } comando)
                return Task.FromResult<IActionResult>(BadRequest(new { errore = "Non è più possibile annullare." }));

            return Esegui(async () =>
            {
                var istante = Orologio.Adesso;
                var notifiche = await _pianificazione.Handle(comando, Orologio.OggiAl(istante), istante);
                await PubblicaNotificheCambiate(notifiche);
                return new { };
            });
        }

        private static GestisciBarcaCommand Comando(DatiGestioneBarca dati)
        {
            var istante = Orologio.Adesso;
            return new(dati.BarcaId, dati.Versione, dati.Azione, dati.Data, dati.Slot, dati.NuovoTeamId,
                Orologio.OggiAl(istante), istante, dati.Confermato);
        }
    }

    public record DatiGestioneBarca(Guid BarcaId, string Versione, AzioneGestioneBarca Azione,
        DateOnly? Data, Slot? Slot, Guid? NuovoTeamId, bool Confermato);
}
