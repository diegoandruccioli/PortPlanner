using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas
{
    public partial class AuthenticatedBaseController
    {
        // Esegue un comando sullo slot di una barca. La data e l'ora le decide il server, non il browser;
        // una regola che impedisce l'operazione diventa una risposta 400 con il messaggio per l'utente.
        protected async Task<IActionResult> Esegui<TEsito>(ComandoSlot cmd, Func<Task<TEsito>> comando)
        {
            if (cmd == null)
                return BadRequest(new { errore = "Richiesta non valida." });

            cmd.Oggi = Orologio.Oggi;
            cmd.Istante = Orologio.Adesso;

            return await Esegui(comando);
        }

        protected async Task<IActionResult> Esegui<TEsito>(Func<Task<TEsito>> comando)
        {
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
