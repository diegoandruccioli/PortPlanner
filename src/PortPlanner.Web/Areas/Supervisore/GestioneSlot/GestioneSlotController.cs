using System;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Segnaposto della pagina 2.1 (#44): l'indirizzo e i parametri restano questi.
    public partial class GestioneSlotController : SupervisoreBaseController
    {
        [HttpGet]
        public virtual IActionResult Index(Guid barcaId, DateOnly data, Slot slot)
        {
            ViewData["BarcaId"] = barcaId;
            ViewData["Data"] = data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return View();
        }
    }
}
