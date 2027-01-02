using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Richieste;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class RichiesteController : SupervisoreBaseController
    {
        private readonly RichiesteService _richieste;

        public RichiesteController(RichiesteService richieste)
        {
            _richieste = richieste;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Conteggio() =>
            Json(new { inAttesa = await _richieste.Query(new ContaRichiesteInAttesaQuery { Istante = Orologio.Adesso }) });

        [HttpGet]
        public virtual Task<IActionResult> Index(FiltriRichieste filtri) => ElencoRichieste(filtri, null);

        [HttpPost]
        public virtual Task<IActionResult> Accetta([FromBody] Guid id) => DecidiRichiesta(id, true);

        [HttpPost]
        public virtual Task<IActionResult> Rifiuta([FromBody] Guid id) => DecidiRichiesta(id, false);

        [HttpPost]
        public virtual Task<IActionResult> Annulla([FromBody] string gettone) => AnnullaRichiestaDecisa(gettone);
    }
}
