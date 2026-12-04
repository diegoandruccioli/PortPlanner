using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Domain;
using PortPlanner.Services.Notifiche;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Base dell'area Dipendente: gli altri profili tornano alla propria home.
    [Area("Dipendente")]
    [Authorize]
    public partial class DipendenteBaseController : AuthenticatedBaseController
    {
        public const string SnapshotDisponibilitaTempDataKey = "DipendenteSnapshotDisponibilita";
        public const string SnapshotPreferenzeTempDataKey = "DipendenteSnapshotPreferenze";
        public const string SnapshotNotificheLetteTempDataKey = "DipendenteSnapshotNotificheLette";

        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            base.OnActionExecuting(context);
            if (context.Result != null || Identita == null)
                return;

            if (Identita.Profilo != PortPlanner.Domain.Profilo.Dipendente)
            {
                context.Result = RedirectToAction("Index", "Home", new { area = Identita.Profilo.ToString() });
                return;
            }

            if (Identita.DipendenteId != null)
            {
                var notifiche = context.HttpContext.RequestServices.GetService<NotificheService>();
                if (notifiche != null)
                    ViewData["NotificheNonLette"] = await notifiche.ContaNonLetti(Identita.DipendenteId.Value);
            }

            var executed = await next();
            base.OnActionExecuted(executed);
        }
    }
}
