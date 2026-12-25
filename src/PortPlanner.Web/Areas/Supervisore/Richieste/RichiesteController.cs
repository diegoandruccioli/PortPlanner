using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class RichiesteController : SupervisoreBaseController
    {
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
