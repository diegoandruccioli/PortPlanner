using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR.Hubs.Events;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Gestisce il calendario delle assenze, le richieste in attesa e la registrazione della malattia.
    public partial class AssenzeController : SupervisoreBaseController
    {
        private readonly AssenzeService _assenzeService;

        static AssenzeController()
        {
            ModelUnbinderHelpers.ModelUnbinders.Add(typeof(Areas.Supervisore.Assenze.IndexViewModel), new SimplePropertyModelUnbinder());
        }

        public AssenzeController(AssenzeService assenzeService)
        {
            _assenzeService = assenzeService;
        }

        // Mostra il calendario mensile delle assenze approvate o la scheda delle richieste in attesa.
        [HttpGet]
        public virtual async Task<IActionResult> Index(Areas.Supervisore.Assenze.IndexViewModel model)
        {
            var oggi = Orologio.Oggi;
            var calendario = await _assenzeService.Query(model.ToCalendarioAssenzeMeseQuery(oggi));
            var richieste = await _assenzeService.Query(new RichiesteAssenzaInAttesaQuery
            {
                Istante = Orologio.Adesso
            });
            model.SetAssenze(calendario, richieste, oggi);

            return View(model);
        }

        // Approva una richiesta di assenza in attesa.
        [HttpPost]
        public virtual Task<IActionResult> Approva(
            [FromBody] PortPlanner.Web.Areas.Supervisore.Assenze.ApprovaViewModel model) =>
            EseguiAssenza(model, async () =>
            {
                var esito = await _assenzeService.Handle(model.ToApprovaAssenzaCommand(UtenteId, Orologio.Adesso));
                await PubblicaNotificheCambiate(esito.Assenza.DipendenteId, Array.Empty<Guid>());
                await Pubblica(new HomeAggiornataEvent());
                return Json(new
                {
                    ok = true,
                    assenzaId = esito.Assenza.Id,
                    statoPrima = StatoAssenza.InAttesa,
                    statoDopo = esito.Assenza.Stato
                });
            });

        // Rifiuta una richiesta di assenza in attesa con motivo facoltativo.
        [HttpPost]
        public virtual Task<IActionResult> Rifiuta(
            [FromBody] PortPlanner.Web.Areas.Supervisore.Assenze.RifiutaViewModel model) =>
            EseguiAssenza(model, async () =>
            {
                var esito = await _assenzeService.Handle(model.ToRifiutaAssenzaCommand(UtenteId, Orologio.Adesso));
                await PubblicaNotificheCambiate(esito.DipendenteId, Array.Empty<Guid>());
                await Pubblica(new HomeAggiornataEvent());
                return Json(new
                {
                    ok = true,
                    assenzaId = esito.Id,
                    statoPrima = StatoAssenza.InAttesa,
                    statoDopo = esito.Stato
                });
            });

        // Annulla in modo monouso la decisione precedente su un'assenza.
        [HttpPost]
        public virtual Task<IActionResult> AnnullaDecisione(
            [FromBody] PortPlanner.Web.Areas.Supervisore.Assenze.AnnullaDecisioneRichiesta richiesta) =>
            EseguiAssenza(richiesta, async () =>
            {
                var esito = await _assenzeService.Handle(new AnnullaDecisioneAssenzaCommand
                {
                    AssenzaId = richiesta.AssenzaId,
                    DecisoreId = UtenteId,
                    StatoPrima = richiesta.StatoPrima,
                    StatoDopo = richiesta.StatoDopo,
                    Istante = Orologio.Adesso
                });
                await PubblicaNotificheCambiate(esito.DipendenteId, Array.Empty<Guid>());
                await Pubblica(new HomeAggiornataEvent());
                return Json(new { ok = true, assenzaId = esito.Id, stato = esito.Stato });
            });

        // Registra una malattia per un dipendente (solo supervisore).
        [HttpPost]
        [AllowAnonymous]
        public virtual async Task<IActionResult> RegistraMalattia(
            [FromBody] PortPlanner.Web.Areas.Supervisore.Assenze.RegistraMalattiaViewModel model)
        {
            if (User.Identity?.IsAuthenticated != true)
                return Challenge();
            if (!User.IsInRole(Profili.Supervisore))
            {
                // Il capogruppo riceve 403 diretto: Forbid() con cookie produrrebbe un redirect.
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            return await EseguiAssenza(model, async () =>
            {
                var esito = await _assenzeService.Handle(model.ToRegistraMalattiaCommand(UtenteId, Orologio.Adesso));
                await PubblicaNotificheCambiate(esito.DipendenteId, Array.Empty<Guid>());
                await Pubblica(new HomeAggiornataEvent());
                return Json(new { ok = true, assenzaId = esito.Id });
            });
        }

        // Restituisce i turni futuri coinvolti da una richiesta di assenza.
        [HttpGet]
        public virtual async Task<IActionResult> TurniCoinvolti(Guid assenzaId)
        {
            var richieste = await _assenzeService.Query(new RichiesteAssenzaInAttesaQuery
            {
                Istante = Orologio.Adesso
            });
            var richiesta = richieste.FirstOrDefault(r => r.Id == assenzaId);
            if (richiesta == null)
                return NotFound();

            return Json(new
            {
                assenzaId,
                turni = richiesta.TurniCoinvolti.Select(t => new
                {
                    t.AssegnazionePersonaId,
                    t.BarcaId,
                    t.BarcaNome,
                    t.TeamId,
                    t.Data,
                    t.Slot,
                    t.Ruolo,
                    descrizione = $"{t.BarcaNome} · {t.Data:dd/MM/yyyy} · {t.Slot.OraInizio():00}:00–{t.Slot.OraFine():00}:00 · {t.Ruolo}"
                })
            });
        }

        private async Task<IActionResult> EseguiAssenza<T>(
            T richiesta,
            Func<Task<IActionResult>> comando) where T : class
        {
            if (richiesta == null)
                return BadRequest(new { errore = "Richiesta non valida." });

            try
            {
                return await comando();
            }
            catch (OperazioneNonConsentitaException ex)
            {
                return BadRequest(new { errore = ex.Message });
            }
        }
    }
}
