using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class UtentiController
    {
        [HttpGet]
        public virtual async Task<IActionResult> ConfermaEliminazione(Guid id, string ritorno)
        {
            var dati = await _anagrafica.Query(new AnteprimaEliminazioneQuery(id, Orologio.Adesso));
            ViewData["Ritorno"] = ritorno;
            return dati == null ? NotFound() : View(dati);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Elimina(Guid id, Guid? sostitutoId, string versione, string ritorno)
        {
            if (!ModelState.IsValid)
                return BadRequest();
            try
            {
                var nome = await _anagrafica.Handle(new EliminaLavoratoreCommand(id, sostitutoId, versione, Orologio.Adesso));
                if (nome == null)
                    return NotFound();
                await Pubblica(new PortPlanner.Web.SignalR.Hubs.Events.HomeAggiornataEvent());
                TempData["LavoratoreEliminato"] = $"{nome} eliminato";
                return Url.IsLocalUrl(ritorno) ? LocalRedirect(ritorno) : RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError("", ex.Message);
                var dati = await _anagrafica.Query(new AnteprimaEliminazioneQuery(id, Orologio.Adesso));
                ViewData["Ritorno"] = ritorno;
                Response.StatusCode = 409;
                return dati == null ? NotFound() : View("ConfermaEliminazione", dati);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> AnnullaCreazione(Guid id)
        {
            if (TempData["LavoratoreCreatoId"] as string != ChiaveUndo(id) ||
                TempData["LavoratoreCreatoVersione"] is not string versione)
                return Conflict("Questa creazione non può più essere annullata.");

            try
            {
                var nome = await _anagrafica.Handle(new EliminaLavoratoreCommand(id, null, versione, Orologio.Adesso, true));
                if (nome == null)
                    return NotFound();
                await Pubblica(new PortPlanner.Web.SignalR.Hubs.Events.HomeAggiornataEvent());
                TempData["LavoratoreEliminato"] = "Creazione annullata.";
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(ex.Message);
            }
        }
    }
}
