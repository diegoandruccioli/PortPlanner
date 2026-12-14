using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public partial class RichiesteController : CapogruppoBaseController
    {
        [HttpGet]
        public virtual Task<IActionResult> Index(FiltriRichieste filtri) =>
            Identita.DipendenteId is Guid capogruppo
                ? ElencoRichieste(filtri, capogruppo)
                : Task.FromResult<IActionResult>(Forbid());

        [HttpPost, ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Accetta([FromBody] Guid id) => DecidiRichiesta(id, true);

        [HttpPost, ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Rifiuta([FromBody] Guid id) => DecidiRichiesta(id, false);

        [HttpPost, ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Annulla([FromBody] string gettone) => AnnullaRichiestaDecisa(gettone);
    }
}
