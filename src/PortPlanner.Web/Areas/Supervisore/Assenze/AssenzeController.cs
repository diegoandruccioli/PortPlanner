using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR.Hubs.Events;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Gestisce il calendario delle assenze, le richieste in attesa e la registrazione della malattia.
    public partial class AssenzeController : SupervisoreBaseController
    {
        private readonly AssenzeService _assenzeService;

        public AssenzeController(AssenzeService assenzeService)
        {
            _assenzeService = assenzeService;
        }

        // Mostra il calendario mensile delle assenze approvate o la scheda delle richieste in attesa.
        [HttpGet]
        public virtual async Task<IActionResult> Index(int? anno, int? mese, string tab = "calendario")
        {
            var oggi = Orologio.Oggi;
            var annoScelto = anno ?? oggi.Year;
            var meseScelto = mese is >= 1 and <= 12 ? mese.Value : oggi.Month;
            var calendario = await _assenzeService.Query(new CalendarioAssenzeMeseQuery
            {
                Anno = annoScelto,
                Mese = meseScelto
            });
            var richieste = await _assenzeService.Query(new RichiesteAssenzaInAttesaQuery
            {
                Istante = Orologio.Adesso
            });

            return View(new Areas.Supervisore.Assenze.IndexViewModel
            {
                SchedaAttiva = string.Equals(tab, "richieste", StringComparison.OrdinalIgnoreCase) ? "richieste" : "calendario",
                Calendario = calendario,
                Richieste = richieste,
                Dipendenti = calendario.Persone,
                Oggi = oggi
            });
        }

        // Approva una richiesta di assenza in attesa.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Approva(
            [FromBody] PortPlanner.Web.Areas.Supervisore.Assenze.ApprovaRichiesta richiesta) =>
            EseguiAssenza(richiesta, async () =>
            {
                var esito = await _assenzeService.Handle(new ApprovaAssenzaCommand
                {
                    AssenzaId = richiesta.AssenzaId,
                    DecisoreId = UtenteCorrenteId(),
                    Istante = Orologio.Adesso
                });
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
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Rifiuta(
            [FromBody] PortPlanner.Web.Areas.Supervisore.Assenze.RifiutaRichiesta richiesta) =>
            EseguiAssenza(richiesta, async () =>
            {
                var esito = await _assenzeService.Handle(new RifiutaAssenzaCommand
                {
                    AssenzaId = richiesta.AssenzaId,
                    DecisoreId = UtenteCorrenteId(),
                    MotivoRifiuto = richiesta.Motivo,
                    Istante = Orologio.Adesso
                });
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
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> AnnullaDecisione(
            [FromBody] PortPlanner.Web.Areas.Supervisore.Assenze.AnnullaDecisioneRichiesta richiesta) =>
            EseguiAssenza(richiesta, async () =>
            {
                var esito = await _assenzeService.Handle(new AnnullaDecisioneAssenzaCommand
                {
                    AssenzaId = richiesta.AssenzaId,
                    DecisoreId = UtenteCorrenteId(),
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
        [ValidateAntiForgeryToken]
        [AllowAnonymous]
        public virtual async Task<IActionResult> RegistraMalattia(
            [FromBody] PortPlanner.Web.Areas.Supervisore.Assenze.RegistraMalattiaRichiesta richiesta)
        {
            if (User.Identity?.IsAuthenticated != true)
                return Challenge();
            if (!User.IsInRole(Profili.Supervisore))
            {
                // Il capogruppo riceve 403 diretto: Forbid() con cookie produrrebbe un redirect.
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            return await EseguiAssenza(richiesta, async () =>
            {
                var esito = await _assenzeService.Handle(new RegistraMalattiaCommand
                {
                    DipendenteId = richiesta.DipendenteId,
                    Dal = richiesta.Dal,
                    Al = richiesta.Al,
                    Motivo = richiesta.Motivo,
                    DecisoreId = UtenteCorrenteId(),
                    Istante = Orologio.Adesso
                });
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
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { errore = ex.Message });
            }
        }

        private Guid UtenteCorrenteId() =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }
}
