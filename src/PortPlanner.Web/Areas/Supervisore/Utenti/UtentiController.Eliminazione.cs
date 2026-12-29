using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class UtentiController
    {
        [HttpGet]
        public virtual async Task<IActionResult> ConfermaEliminazione(Guid id, string ritorno)
        {
            var dati = await _anagrafica.Query(new AnteprimaEliminazioneQuery { Id = id, Istante = Orologio.Adesso });
            if (dati == null)
                return NotFound();
            var model = new ConfermaEliminazioneViewModel();
            model.SetAnteprima(dati, ritorno);
            return View(model);
        }

        [HttpPost]
        public virtual async Task<IActionResult> Elimina(EliminazioneViewModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest();
            try
            {
                var nome = await _anagrafica.Handle(model.ToEliminaLavoratoreCommand(Orologio.Adesso));
                if (nome == null)
                    return NotFound();
                await Pubblica(new PortPlanner.Web.SignalR.Hubs.Events.HomeAggiornataEvent());
                TempData["LavoratoreEliminato"] = $"{nome} eliminato";
                return Url.IsLocalUrl(model.Ritorno) ? LocalRedirect(model.Ritorno) : RedirectToAction(Actions.Index());
            }
            catch (OperazioneNonConsentitaException ex)
            {
                ModelState.AddModelError("", ex.Message);
                var dati = await _anagrafica.Query(new AnteprimaEliminazioneQuery
                {
                    Id = model.Id,
                    Istante = Orologio.Adesso
                });
                Response.StatusCode = 409;
                if (dati == null)
                    return NotFound();
                var pagina = new ConfermaEliminazioneViewModel();
                pagina.SetAnteprima(dati, model.Ritorno);
                return View("ConfermaEliminazione", pagina);
            }
        }

        [HttpPost]
        public virtual async Task<IActionResult> AnnullaCreazione(Guid id)
        {
            if (TempData["LavoratoreCreatoId"] as string != ChiaveUndo(id) ||
                TempData["LavoratoreCreatoVersione"] is not string versione)
                return Conflict("Questa creazione non può più essere annullata.");

            try
            {
                var nome = await _anagrafica.Handle(new EliminaLavoratoreCommand
                {
                    Id = id,
                    Versione = versione,
                    Istante = Orologio.Adesso,
                    AnnullaCreazione = true
                });
                if (nome == null)
                    return NotFound();
                await Pubblica(new PortPlanner.Web.SignalR.Hubs.Events.HomeAggiornataEvent());
                TempData["LavoratoreEliminato"] = "Creazione annullata.";
                return RedirectToAction(Actions.Index());
            }
            catch (OperazioneNonConsentitaException ex)
            {
                return Conflict(ex.Message);
            }
        }
    }
}
