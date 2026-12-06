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
        public virtual async Task<IActionResult> Approva(Guid assenzaId)
        {
            var esito = await _assenzeService.Handle(new ApprovaAssenzaCommand
            {
                AssenzaId = assenzaId,
                DecisoreId = UtenteCorrenteId(),
                Istante = Orologio.Adesso
            });
            return Json(new
            {
                ok = true,
                assenzaId = esito.Assenza.Id,
                statoPrima = StatoAssenza.InAttesa,
                statoDopo = esito.Assenza.Stato
            });
        }

        // Rifiuta una richiesta di assenza in attesa con motivo facoltativo.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Rifiuta(Guid assenzaId, string motivo)
        {
            var esito = await _assenzeService.Handle(new RifiutaAssenzaCommand
            {
                AssenzaId = assenzaId,
                DecisoreId = UtenteCorrenteId(),
                MotivoRifiuto = motivo,
                Istante = Orologio.Adesso
            });
            return Json(new
            {
                ok = true,
                assenzaId = esito.Id,
                statoPrima = StatoAssenza.InAttesa,
                statoDopo = esito.Stato
            });
        }

        // Annulla in modo monouso la decisione precedente su un'assenza.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> AnnullaDecisione(Guid assenzaId, StatoAssenza statoPrima, StatoAssenza statoDopo)
        {
            var esito = await _assenzeService.Handle(new AnnullaDecisioneAssenzaCommand
            {
                AssenzaId = assenzaId,
                DecisoreId = UtenteCorrenteId(),
                StatoPrima = statoPrima,
                StatoDopo = statoDopo,
                Istante = Orologio.Adesso
            });
            return Json(new { ok = true, assenzaId = esito.Id, stato = esito.Stato });
        }

        // Registra una malattia per un dipendente (solo supervisore).
        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowAnonymous]
        public virtual async Task<IActionResult> RegistraMalattia(Guid dipendenteId, DateOnly dal, DateOnly al, string motivo)
        {
            if (User.Identity?.IsAuthenticated != true)
                return Challenge();
            if (!User.IsInRole(Profili.Supervisore))
            {
                // Il capogruppo riceve 403 diretto: Forbid() con cookie produrrebbe un redirect.
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var esito = await _assenzeService.Handle(new RegistraMalattiaCommand
            {
                DipendenteId = dipendenteId,
                Dal = dal,
                Al = al,
                Motivo = motivo,
                DecisoreId = UtenteCorrenteId(),
                Istante = Orologio.Adesso
            });
            return Json(new { ok = true, assenzaId = esito.Id });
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
                turni = richiesta.TurniCoinvolti
            });
        }
        private Guid UtenteCorrenteId() =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }
}
