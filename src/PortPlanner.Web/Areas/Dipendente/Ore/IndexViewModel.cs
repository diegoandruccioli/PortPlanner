using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Infrastructure;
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
        public string Periodo { get; set; } = "settimana";
        public DateOnly InizioSettimana => DataRiferimento.InizioSettimana();
        public DateOnly FineSettimana => InizioSettimana.AddDays(6);
        public DateOnly InizioMese => new(DataRiferimento.Year, DataRiferimento.Month, 1);
        public DateOnly FineMese => new(DataRiferimento.Year, DataRiferimento.Month,
            DateTime.DaysInMonth(DataRiferimento.Year, DataRiferimento.Month));
        public DateOnly InizioAnno => new(DataRiferimento.Year, 1, 1);
        public DateOnly FineAnno => new(DataRiferimento.Year, 12, 31);
        public DateOnly InizioPeriodo => Periodo switch
        {
            "mese" => InizioMese,
            "anno" => InizioAnno,
            _ => InizioSettimana
        };
        public DateOnly FinePeriodo => Periodo switch
        {
            "mese" => FineMese,
            "anno" => FineAnno,
            _ => FineSettimana
        };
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

        public RiepilogoOreQuery ToRiepilogoOreQuery(Guid dipendenteId, DateTimeOffset istante) => new()
        {
            DipendenteId = dipendenteId,
            Data = DataRiferimento,
            Istante = istante,
            IncludiSettimaneDelMese = true
        };

        // Un solo intervallo copre l'anno e la settimana di riferimento, che può uscire dall'anno.
        public TurniRiepilogoOreQuery ToTurniRiepilogoOreQuery(Guid dipendenteId, DateTimeOffset istante) => new()
        {
            DipendenteId = dipendenteId,
            Dal = InizioSettimana < InizioAnno ? InizioSettimana : InizioAnno,
            Al = FineSettimana > FineAnno ? FineSettimana : FineAnno,
            Istante = istante
        };
    }
}
