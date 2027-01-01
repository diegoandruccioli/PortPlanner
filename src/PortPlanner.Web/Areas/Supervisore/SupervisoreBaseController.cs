using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Base di tutte le pagine del Supervisore: chi ha un altro profilo viene respinto.
    [Area("Supervisore")]
    [Authorize(Roles = Profili.Supervisore)]
    public partial class SupervisoreBaseController : AuthenticatedBaseController
    {
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            base.OnActionExecuting(context);
            if (context.Result != null || Identita == null)
                return;

            await ImpostaConteggioRichiesteInAttesa(null);
            base.OnActionExecuted(await next());
        }
    }
}
