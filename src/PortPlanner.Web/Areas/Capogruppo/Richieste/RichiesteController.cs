using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Richieste;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public partial class RichiesteController : CapogruppoBaseController
    {
        private readonly RichiesteService _richieste;

        public RichiesteController(RichiesteService richieste)
        {
            _richieste = richieste;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Conteggio() =>
            Json(new { inAttesa = await _richieste.Query(new ContaRichiesteInAttesaQuery { CapogruppoId = Identita.DipendenteId, Istante = Orologio.Adesso }) });

        [HttpGet]
        public virtual Task<IActionResult> Index(FiltriRichieste filtri) =>
            Identita.DipendenteId is Guid capogruppo
                ? ElencoRichieste(filtri, capogruppo)
                : Task.FromResult<IActionResult>(Forbid());

        [HttpPost]
        public virtual Task<IActionResult> Accetta([FromBody] Guid id) => DecidiRichiesta(id, true);

        [HttpPost]
        public virtual Task<IActionResult> Rifiuta([FromBody] Guid id) => DecidiRichiesta(id, false);

        [HttpPost]
        public virtual Task<IActionResult> Annulla([FromBody] string gettone) => AnnullaRichiestaDecisa(gettone);
    }
}
