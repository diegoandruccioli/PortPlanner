using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Notifiche;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Base dell'area Dipendente: chi ha un altro profilo viene respinto.
    [Area("Dipendente")]
    [Authorize(Roles = Profili.Dipendente)]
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

            if (Identita.DipendenteId != null)
            {
                var notifiche = context.HttpContext.RequestServices.GetService<NotificheService>();
                if (notifiche != null)
                    ViewData["NotificheNonLette"] = await notifiche.Query(new ContaNotificheNonLetteQuery
                    {
                        DipendenteId = Identita.DipendenteId.Value
                    });
            }

            var executed = await next();
            base.OnActionExecuted(executed);
        }
    }
}
