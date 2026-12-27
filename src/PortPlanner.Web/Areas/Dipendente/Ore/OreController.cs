using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;
using OreViewModel = PortPlanner.Web.Areas.Dipendente.Ore.IndexViewModel;
using PortPlanner.Infrastructure;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Gestisce la consultazione delle ore pianificate del dipendente.
    public partial class OreController : DipendenteBaseController
    {
        private readonly TurniService _turni;
        private readonly ValidazioneService _validazione;

        public OreController(TurniService turni, ValidazioneService validazione)
        {
            _turni = turni;
            _validazione = validazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(string periodo = "settimana", DateOnly? data = null)
        {
            if (Identita.DipendenteId is not { } dipendenteId)
                return Forbid();
            if (!ModelState.IsValid)
                return BadRequest("La data del periodo non è valida.");

            periodo = periodo?.ToLowerInvariant();
            if (periodo is not ("settimana" or "mese" or "anno"))
                return BadRequest("Seleziona un periodo valido.");

            var istante = Orologio.Adesso;
            var oggi = Orologio.OggiAl(istante);
            var dataRiferimento = data ?? oggi;
            var giorniDaLunedi = ((int)dataRiferimento.DayOfWeek + 6) % 7;
            if (dataRiferimento < DateOnly.MinValue.AddDays(giorniDaLunedi)
                || dataRiferimento > DateOnly.MaxValue.InizioSettimana().AddDays(-1))
                return BadRequest("Seleziona una data che appartiene a una settimana completa.");

            var model = new OreViewModel
            {
                NomeCompleto = Identita.NomeCompleto,
                Iniziali = Identita.Iniziali,
                DataRiferimento = dataRiferimento,
                Periodo = periodo
            };
            model.Riepilogo = await _validazione.Query(model.ToRiepilogoOreQuery(dipendenteId, istante));
            model.Turni = await _turni.Query(model.ToTurniRiepilogoOreQuery(dipendenteId, istante));

            return View(model);
        }
    }
}
