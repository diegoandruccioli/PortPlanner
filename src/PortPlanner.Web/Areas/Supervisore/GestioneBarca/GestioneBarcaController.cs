using System;
using Microsoft.AspNetCore.Mvc;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Segnaposto della maschera 3.0 (#46), che si apre dalla barra della barca.
    public partial class GestioneBarcaController : SupervisoreBaseController
    {
        [HttpGet]
        public virtual IActionResult Index(Guid barcaId)
        {
            return View();
        }
    }
}
