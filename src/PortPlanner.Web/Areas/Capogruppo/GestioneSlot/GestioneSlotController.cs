using System;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Segnaposto della pagina 2.1 (#98), che si apre dagli slot del team.
    public partial class GestioneSlotController : CapogruppoBaseController
    {
        [HttpGet]
        public virtual IActionResult Index(Guid barcaId, DateOnly data, Slot slot)
        {
            return View();
        }
    }
}
