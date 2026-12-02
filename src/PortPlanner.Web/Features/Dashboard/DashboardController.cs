using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Web.Areas;

namespace PortPlanner.Web.Features.Dashboard
{
    // Destinazione del login: manda ogni profilo alla propria home o schermata iniziale.
    public partial class DashboardController : AuthenticatedBaseController
    {
        [HttpGet]
        public virtual IActionResult Index()
        {
            if (Identita.Profilo == Profilo.Dipendente)
                return RedirectToAction("Index", "Turni", new { area = "Dipendente" });

            return RedirectToAction("Index", "Home", new { area = Identita.Profilo.ToString() });
        }
    }
}
