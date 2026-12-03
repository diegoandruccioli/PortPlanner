using System;
using Microsoft.AspNetCore.Mvc;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Segnaposto della maschera 3.0 (#46), che si apre da «Pianifica» e dalla barca gestita.
    public partial class GestioneBarcaController : CapogruppoBaseController
    {
        [HttpGet]
        public virtual IActionResult Index(Guid barcaId)
        {
            return View();
        }
    }
}
