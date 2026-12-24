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

            ViewData["GestioneBarca"] = barca;
            return View("~/Areas/Supervisore/Home/Index.cshtml", await HomeController.CreaModello(_pianificazione, Url));
        }

        [HttpPost]
        public virtual Task<IActionResult> Anteprima([FromBody] DatiGestioneBarca dati) =>
            dati == null || !ModelState.IsValid ? Task.FromResult<IActionResult>(BadRequest())
                : Esegui(() => _pianificazione.Query(Comando(dati)));

        [HttpPost]
        public virtual Task<IActionResult> Modifica([FromBody] DatiGestioneBarca dati) =>
            dati == null || !ModelState.IsValid ? Task.FromResult<IActionResult>(BadRequest()) : Esegui(async () =>
            {
                var esito = await _pianificazione.Handle(Comando(dati));
                var gettone = _annulla.Registra(UtenteId, esito.Annulla);
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
                return new { esito.Barca, esito.Team, esito.Avvisati, gettone };
            });

        [HttpPost]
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
            return new GestisciBarcaCommand
            {
                BarcaId = dati.BarcaId,
                Versione = dati.Versione,
                Azione = dati.Azione,
                Data = dati.Data,
                Slot = dati.Slot,
                NuovoTeamId = dati.NuovoTeamId,
                Oggi = Orologio.OggiAl(istante),
                Istante = istante,
                Confermato = dati.Confermato
            };
        }
    }

    public class DatiGestioneBarca
    {
        public Guid BarcaId { get; set; }
        public string Versione { get; set; }
        public AzioneGestioneBarca Azione { get; set; }
        public DateOnly? Data { get; set; }
        public Slot? Slot { get; set; }
        public Guid? NuovoTeamId { get; set; }
        public bool Confermato { get; set; }
    }
}
