using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Web.Areas.Capogruppo;

namespace PortPlanner.Web.Infrastructure
{
    // Il link "indietro" della 2.1 e della 3.0 del capogruppo: torna alla griglia da cui si è entrati.
    // Dalla Pianificazione riapre lo stesso periodo; ogni altro valore vale come Home.
    public static class RitornoDelCapogruppo
    {
        public static (string Indirizzo, string Testo) Ritorno(this IUrlHelper url, HttpRequest richiesta)
        {
            if (Provenienza.Leggi(richiesta.Query[Provenienza.Parametro]) == null)
                return (url.Action("Index", "Home", new { area = "Capogruppo" }), "Home");

            var dal = PianificazioneViewModel.Inizio(richiesta.Query[PianificazioneViewModel.ParametroPeriodo], Orologio.Oggi);

            return (url.Action("Index", "Pianificazione", new { area = "Capogruppo", dal = dal.PerIndirizzo() }), "Pianificazione");
        }
    }
}
