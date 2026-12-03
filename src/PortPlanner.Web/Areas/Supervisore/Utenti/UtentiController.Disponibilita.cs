using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class UtentiController
    {
        private void ImpostaMessaggioDisponibilita(string messaggio)
        {
            TempData.Remove("LavoratoreUndoId");
            TempData.Remove("LavoratoreUndoDati");
            TempData.Remove("LavoratoreCreatoId");
            TempData.Remove("LavoratoreCreatoVersione");
            TempData["MessaggioLavoratore"] = messaggio;
        }

        private async Task CaricaDisponibilita(Guid id, TipoContratto contratto, DateOnly? settimana)
        {
            var oggi = Oggi;
            var settimanaCorrente = DisponibilitaService.InizioSettimana(oggi);
            ViewData["Preferenze"] = await _disponibilita.Query(new PreferenzeSlotQuery { DipendenteId = id });
            ViewData["SettimanaCorrente"] = settimanaCorrente;
            if (contratto == TipoContratto.AChiamata)
            {
                var inizio = DisponibilitaService.InizioSettimana(settimana ?? oggi);
                ViewData["Disponibilita"] = await _disponibilita.Query(new DisponibilitaSettimanaQuery
                {
                    DipendenteId = id, InizioSettimana = inizio > DateOnly.MaxValue.AddDays(-6) ? settimanaCorrente : inizio,
                    Oggi = oggi
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> SalvaPreferenze(Guid id, Slot[] slot)
        {
            if (!ModelState.IsValid)
                return BadRequest();
            try
            {
                await _disponibilita.Handle(new SalvaPreferenzeSlotCommand { DipendenteId = id, Slot = slot.ToList() });
                ImpostaMessaggioDisponibilita("Preferenze di slot aggiornate.");
                return RedirectToAction(nameof(Dettaglio), new { id });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> SalvaDisponibilita(Guid id, DateOnly settimana, DateOnly[] disponibili)
        {
            if (!ModelState.IsValid || settimana.DayOfWeek != DayOfWeek.Monday ||
                settimana > DateOnly.MaxValue.AddDays(-6) ||
                disponibili.Any(g => g < settimana || g > settimana.AddDays(6)))
                return BadRequest();

            try
            {
                var oggi = Oggi;
                var corrente = await _disponibilita.Query(new DisponibilitaSettimanaQuery
                {
                    DipendenteId = id, InizioSettimana = settimana, Oggi = oggi
                });
                await _disponibilita.Handle(new SalvaDisponibilitaCommand
                {
                    DipendenteId = id, InizioSettimana = settimana, Oggi = oggi,
                    Giorni = corrente.Giorni.Select(g => new DisponibilitaGiornoDTO
                    {
                        Data = g.Data, Disponibile = g.Modificabile ? disponibili.Contains(g.Data) : g.Disponibile
                    }).ToList()
                });
                ImpostaMessaggioDisponibilita("Disponibilità aggiornata.");
                return RedirectToAction(nameof(Dettaglio), new { id, settimana });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
        }
    }
}
