using System;
using JsonSerializer = System.Text.Json.JsonSerializer;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.Turni;
using PortPlanner.Web.Infrastructure;
using DisponibilitaViewModel = PortPlanner.Web.Areas.Dipendente.Disponibilita.IndexViewModel;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Gestisce la disponibilità settimanale del dipendente a chiamata.
    public partial class DisponibilitaController : DipendenteBaseController
    {
        private readonly DisponibilitaService _disponibilita;
        private readonly TurniService _turni;

        public DisponibilitaController(DisponibilitaService disponibilita, TurniService turni)
        {
            _disponibilita = disponibilita;
            _turni = turni;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(DateOnly? inizioSettimana)
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var oggi = Orologio.Oggi;
            var dipendenteId = Identita.DipendenteId.Value;
            if (await EContratto(dipendenteId, oggi))
                return RedirectToAction(MVC.Dipendente.Turni.ActionNames.Index, MVC.Dipendente.Turni.Name);

            var settimanaPredefinita = oggi.InizioSettimana().AddDays(7);
            var inizio = inizioSettimana ?? settimanaPredefinita;
            if (!DisponibilitaService.SettimanaNellIntervallo(inizio, oggi))
            {
                Alerts.AddError(this, "La settimana richiesta è fuori dall'intervallo consentito.", 6000);
                return RedirectToAction(nameof(Index), new { inizioSettimana = settimanaPredefinita });
            }
            if (inizio != inizio.InizioSettimana())
                return BadRequest("La settimana deve iniziare di lunedì.");

            var settimana = await _disponibilita.Query(new DisponibilitaSettimanaQuery
            {
                DipendenteId = dipendenteId,
                InizioSettimana = inizio,
                Oggi = oggi
            });

            ViewData["Title"] = "Disponibilità";
            return View(new DisponibilitaViewModel
            {
                NomeCompleto = Identita.NomeCompleto,
                Iniziali = Identita.Iniziali,
                Oggi = oggi,
                InizioSettimana = settimana.InizioSettimana,
                Giorni = settimana.Giorni
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Salva(DisponibilitaViewModel model)
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var oggi = Orologio.Oggi;
            var dipendenteId = Identita.DipendenteId.Value;
            if (await EContratto(dipendenteId, oggi))
                return RedirectToAction(MVC.Dipendente.Turni.ActionNames.Index, MVC.Dipendente.Turni.Name);

            TempData.Remove(SnapshotDisponibilitaTempDataKey);
            TempData.Remove(SnapshotPreferenzeTempDataKey);
            var settimanaPredefinita = oggi.InizioSettimana().AddDays(7);
            if (!DisponibilitaService.SettimanaNellIntervallo(model.InizioSettimana, oggi))
            {
                Alerts.AddError(this, "La settimana richiesta è fuori dall'intervallo consentito.", 6000);
                return RedirectToAction(nameof(Index), new { inizioSettimana = settimanaPredefinita });
            }

            try
            {
                var salvata = await _disponibilita.Handle(new SalvaDisponibilitaCommand
                {
                    DipendenteId = dipendenteId,
                    InizioSettimana = model.InizioSettimana,
                    Oggi = oggi,
                    Giorni = model.Giorni
                });
                TempData[SnapshotDisponibilitaTempDataKey] = JsonSerializer.Serialize(salvata.Snapshot);
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(nameof(Index), new { inizioSettimana = model.InizioSettimana });
            }

            var fineSettimana = model.InizioSettimana.AddDays(6);
            Alerts.AddSuccess(this, $"Disponibilità salvata per {model.InizioSettimana:dd MMM} – {fineSettimana:dd MMM}", 4000);
            return RedirectToAction(nameof(Index), new { inizioSettimana = model.InizioSettimana });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> AnnullaDisponibilita(DateOnly inizioSettimana)
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var dipendenteId = Identita.DipendenteId.Value;
            TempData.Remove(SnapshotPreferenzeTempDataKey);
            var json = TempData[SnapshotDisponibilitaTempDataKey] as string;
            TempData.Remove(SnapshotDisponibilitaTempDataKey);
            var snapshot = json == null ? null : JsonSerializer.Deserialize<RipristinaDisponibilitaCommand>(json);
            if (snapshot == null || snapshot.DipendenteId != dipendenteId
                || snapshot.InizioSettimana != inizioSettimana)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(nameof(Index), new { inizioSettimana });
            }

            try
            {
                await _disponibilita.Handle(snapshot);
            }
            catch (InvalidOperationException)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(nameof(Index), new { inizioSettimana });
            }

            Alerts.AddSuccess(this, "Disponibilità ripristinata.", 4000);
            return RedirectToAction(nameof(Index), new { inizioSettimana });
        }

        private async Task<bool> EContratto(Guid dipendenteId, DateOnly oggi)
        {
            var datiTurni = await _turni.Query(new TurniDipendenteQuery
            {
                DipendenteId = dipendenteId,
                Oggi = oggi,
                Istante = Orologio.Adesso
            });
            return datiTurni.TipoContratto == TipoContratto.AContratto;
        }
    }
}
