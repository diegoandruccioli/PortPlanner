using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PortPlanner.Domain;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Base dell'area Dipendente: gli altri profili tornano alla propria home.
    [Area("Dipendente")]
    [Authorize]
    public partial class DipendenteBaseController : AuthenticatedBaseController
    {
        public const string SnapshotDisponibilitaTempDataKey = "DipendenteSnapshotDisponibilita";
        public const string SnapshotPreferenzeTempDataKey = "DipendenteSnapshotPreferenze";

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            base.OnActionExecuting(context);
            if (context.Result != null || Identita == null || Identita.Profilo == PortPlanner.Domain.Profilo.Dipendente)
                return;

            context.Result = RedirectToAction("Index", "Home", new { area = Identita.Profilo.ToString() });
        }
    }
}
