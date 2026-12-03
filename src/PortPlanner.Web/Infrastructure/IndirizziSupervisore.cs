using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace PortPlanner.Web.Infrastructure
{
    public static class IndirizziSupervisore
    {
        // L'indirizzo di una pagina del supervisore, con i suoi parametri.
        public static string PaginaSupervisore(this IUrlHelper url, string controller, Dictionary<string, string> parametri) =>
            QueryHelpers.AddQueryString(url.Action("Index", controller, new { area = "Supervisore" }), parametri);
    }
}
