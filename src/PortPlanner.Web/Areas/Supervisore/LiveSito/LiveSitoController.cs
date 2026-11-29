using System;
using Microsoft.AspNetCore.Mvc;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Segnaposto della maschera Live sito (#31), che si apre dalla Vista Live.
    public partial class LiveSitoController : SupervisoreBaseController
    {
        [HttpGet]
        public virtual IActionResult Index(Guid sitoId)
        {
            return View();
        }
    }
}
