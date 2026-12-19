using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Web.Areas.Dipendente.Ore
{
    // Raccoglie i riepiloghi e i turni del periodo mostrato al dipendente.
    public class IndexViewModel
    {
        private static readonly CultureInfo CulturaItaliana = CultureInfo.GetCultureInfo("it-IT");

        public string NomeCompleto { get; set; } = string.Empty;
        public string Iniziali { get; set; } = string.Empty;
        public DateOnly DataRiferimento { get; set; }
        public DateOnly InizioPeriodo { get; set; }
        public DateOnly FinePeriodo { get; set; }
        public DateOnly InizioSettimana { get; set; }
        public DateOnly FineSettimana { get; set; }
        public DateOnly InizioMese { get; set; }
        public DateOnly FineMese { get; set; }
        public DateOnly InizioAnno { get; set; }
        public DateOnly FineAnno { get; set; }
        public string Periodo { get; set; } = "settimana";
        public RiepilogoOreDTO Riepilogo { get; set; } = new();
        public IReadOnlyList<TurnoRiepilogoOreDTO> Turni { get; set; } = Array.Empty<TurnoRiepilogoOreDTO>();

        public bool AChiamata => Riepilogo.MonteOre is null;

        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniPeriodo =>
            Turni.Where(t => t.Data >= InizioPeriodo && t.Data <= FinePeriodo).ToArray();

        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniSettimana =>
            Turni.Where(t => t.Data >= InizioSettimana && t.Data <= FineSettimana).ToArray();

        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniMese =>
            Turni.Where(t => t.Data >= InizioMese && t.Data <= FineMese).ToArray();

        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniAnno =>
            Turni.Where(t => t.Data >= InizioAnno && t.Data <= FineAnno).ToArray();

        public string EtichettaSettimana =>
            $"SETTIMANA {InizioSettimana.ToString("d MMM", CulturaItaliana)} – {FineSettimana.ToString("d MMM", CulturaItaliana)}"
                .ToUpper(CulturaItaliana);

        public string EtichettaMese => DataRiferimento.ToString("MMMM", CulturaItaliana).ToUpper(CulturaItaliana);

        public int Giornate(IReadOnlyList<TurnoRiepilogoOreDTO> turni) =>
            turni.Where(t => t.Stato != StatoTurnoRiepilogo.NonSvolto).Select(t => t.Data).Distinct().Count();
    }
}
