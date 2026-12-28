using System;
using System.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace PortPlanner.Web.Features.Home
{
    // Pagina di errore e cambio lingua. Anonimo: servono anche a chi non ha fatto il login.
    [AllowAnonymous]
    public partial class HomeController : Controller
    {
        [HttpPost]
        public virtual IActionResult ChangeLanguageTo(string cultureName)
        {
            if (SupportedCultures.CultureNames.Contains(cultureName, StringComparer.OrdinalIgnoreCase))
            {
                Response.Cookies.Append(
                    CookieRequestCultureProvider.DefaultCookieName,
                    CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(cultureName)),
                    new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), Secure = true });
            }

            // Si torna alla pagina di partenza solo se è di questo sito; il Referer può mancare.
            var referer = Request.GetTypedHeaders().Referer;
            var stessoSito = referer != null && referer.IsAbsoluteUri
                && string.Equals(referer.Authority, Request.Host.Value, StringComparison.OrdinalIgnoreCase);
            var ritorno = stessoSito ? referer.PathAndQuery : "/";

            return LocalRedirect(Url.IsLocalUrl(ritorno) ? ritorno : "/");
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public virtual IActionResult Error()
        {
            return View();
        }
    }
}
