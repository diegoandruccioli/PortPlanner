using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.WebUtilities;

namespace PortPlanner.Web.Infrastructure
{
    public static class IndirizziSupervisore
    {
        // L'indirizzo di una pagina del supervisore, con i parametri che non sono dell'azione.
        public static string PaginaSupervisore(this IUrlHelper url, Task<IActionResult> azione, Dictionary<string, string> parametri) =>
            QueryHelpers.AddQueryString(url.Action(azione), parametri);
    }
}
