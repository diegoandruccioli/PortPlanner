using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Anagrafica;
using Orologio = PortPlanner.Web.Infrastructure.Orologio;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class ModuloLavoratoreViewModel
    {
        public Guid? Id { get; set; }
        public string Team { get; set; }
        public DatiLavoratore Dati { get; set; }
    }

    public partial class UtentiController
    {
        private static DateOnly Oggi => Orologio.Oggi;

        [HttpGet]
        public virtual IActionResult Nuovo() =>
            View("Modulo", new ModuloLavoratoreViewModel { Dati = new DatiLavoratore { DataAssunzione = Oggi } });

        [HttpGet]
        public virtual async Task<IActionResult> Modifica(Guid id, DateOnly? settimana)
        {
            var dati = await _anagrafica.Query(new DatiLavoratoreQuery { DipendenteId = id });
            if (dati == null)
                return NotFound();
            return await MostraModulo(id, dati, settimana);
        }

        [HttpPost]
        public virtual async Task<IActionResult> Salva(Guid? id, DatiLavoratore dati)
        {
            if (!ModelState.IsValid)
                return await MostraModulo(id, dati);

            var risultato = await _anagrafica.Handle(new SalvaLavoratoreCommand
            {
                DipendenteId = id,
                Dati = dati,
                Oggi = Oggi
            });
            if (risultato.Errori.Count != 0)
            {
                foreach (var errore in risultato.Errori)
                    ModelState.AddModelError(errore.Key == "" ? "" : $"Dati.{errore.Key}", errore.Value);
                return await MostraModulo(id, dati);
            }
            if (!risultato.Id.HasValue)
                return NotFound();

            TempData["MessaggioLavoratore"] = id.HasValue
                ? $"Dati di {risultato.NomeCompleto} aggiornati"
                : $"Lavoratore creato: {risultato.NomeCompleto}";
            if (risultato.Precedenti != null)
            {
                TempData["LavoratoreUndoId"] = ChiaveUndo(risultato.Id.Value);
                TempData["LavoratoreUndoDati"] = JsonSerializer.Serialize(risultato.Precedenti);
            }
            else
            {
                TempData["LavoratoreCreatoId"] = ChiaveUndo(risultato.Id.Value);
                TempData["LavoratoreCreatoVersione"] = risultato.Versione;
            }
            return RedirectToAction(Actions.Dettaglio(risultato.Id.Value, null));
        }

        [HttpPost]
        public virtual async Task<IActionResult> AnnullaModifica(Guid id)
        {
            if (TempData["LavoratoreUndoId"] as string != ChiaveUndo(id) ||
                TempData["LavoratoreUndoDati"] is not string json)
                return Conflict("Questa modifica non può più essere annullata.");

            var dati = JsonSerializer.Deserialize<DatiLavoratore>(json);
            var risultato = await _anagrafica.Handle(new SalvaLavoratoreCommand
            {
                DipendenteId = id,
                Dati = dati,
                Oggi = Oggi
            });
            if (!risultato.Id.HasValue)
                return Conflict("I dati sono cambiati e non possono essere ripristinati.");
            TempData["MessaggioLavoratore"] = "Dati precedenti ripristinati.";
            return RedirectToAction(Actions.Dettaglio(id, null));
        }

        private static string ChiaveUndo(Guid id) => $"lavoratore:{id}";

        private async Task<IActionResult> MostraModulo(Guid? id, DatiLavoratore dati, DateOnly? settimana = null)
        {
            var dettaglio = id.HasValue
                ? await _anagrafica.Query(new DettaglioDipendenteQuery { DipendenteId = id.Value, Oggi = Oggi })
                : null;
            if (id.HasValue && dettaglio == null)
                return NotFound();
            if (dettaglio != null)
            {
                dati.TipoContratto = dettaglio.TipoContratto;
                await CaricaDisponibilita(id.Value, dettaglio.TipoContratto, settimana);
            }
            return View("Modulo", new ModuloLavoratoreViewModel { Id = id, Team = dettaglio?.Team, Dati = dati });
        }
    }
}
