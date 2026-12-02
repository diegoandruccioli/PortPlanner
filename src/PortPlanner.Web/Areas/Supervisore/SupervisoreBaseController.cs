using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Base di tutte le pagine del Supervisore: chi ha un altro profilo viene respinto.
    [Area("Supervisore")]
    [Authorize(Roles = Profili.Supervisore)]
    public partial class SupervisoreBaseController : AuthenticatedBaseController
    {
        // Esegue un comando sullo slot di una barca per le pagine 2.0 e 2.1. La data e l'ora le decide il server,
        // non il browser; una regola che impedisce l'operazione diventa una risposta 400 con il messaggio per l'utente.
        protected async Task<IActionResult> Esegui<TEsito>(ComandoSlot cmd, Func<Task<TEsito>> comando)
        {
            if (cmd == null)
                return BadRequest(new { errore = "Richiesta non valida." });

            cmd.Oggi = DateOnly.FromDateTime(DateTime.Today);
            cmd.Istante = DateTimeOffset.Now;

            try
            {
                return Json(await comando());
            }
            catch (OperazioneNonConsentitaException ex)
            {
                return BadRequest(new { errore = ex.Message });
            }
        }
    }
}
