using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PortPlanner.Web.Features.Home
{
    // Pagina di errore di UseExceptionHandler. Anonima: un errore può capitare anche a chi non ha fatto il login.
    [AllowAnonymous]
    public partial class HomeController : Controller
    {
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public virtual IActionResult Error()
        {
            return View();
        }
    }
}
