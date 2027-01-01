using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Avvisi;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Base di tutte le pagine del Capogruppo: chi ha un altro profilo viene respinto.
    [Area("Capogruppo")]
    [Authorize(Roles = Profili.Capogruppo)]
    public partial class CapogruppoBaseController : AuthenticatedBaseController
    {
        public const string SnapshotAvvisiLetteTempDataKey = "CapogruppoSnapshotAvvisiLette";

        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            base.OnActionExecuting(context);
            if (context.Result != null || Identita == null)
                return;

            if (Identita.DipendenteId is { } capogruppoId)
            {
                await ImpostaConteggioRichiesteInAttesa(capogruppoId);
                var avvisi = context.HttpContext.RequestServices.GetRequiredService<AvvisiService>();
                ViewData["AvvisiNonLetti"] = await avvisi.Query(new ContaAvvisiNonLettiQuery { CapogruppoId = capogruppoId });
            }

            var executed = await next();
            base.OnActionExecuted(executed);
        }
    }
}
