using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Web.Areas;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Features.Dashboard
{
    // Destinazione del login: manda ogni profilo alla propria home o schermata iniziale.
    public partial class DashboardController : AuthenticatedBaseController
    {
        [HttpGet]
        public virtual IActionResult Index()
        {
            switch (Identita.Profilo)
            {
                case Profilo.Supervisore:
                    return RedirectToAction(MVC.Supervisore.Home.Index());
                case Profilo.Capogruppo:
                    return RedirectToAction(MVC.Capogruppo.Home.Index());
                default:
                    return RedirectToAction(MVC.Dipendente.Turni.Index());
            }
        }
    }
}
