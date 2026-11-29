using System;
using Microsoft.AspNetCore.Mvc;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Segnaposto della pagina 2.0 (#28): l'indirizzo e i parametri restano questi.
    public partial class DettaglioGiornoController : SupervisoreBaseController
    {
        [HttpGet]
        public virtual IActionResult Index(Guid barcaId, DateOnly data)
        {
            return View();
        }
    }
}
