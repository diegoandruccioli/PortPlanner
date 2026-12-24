using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class RigaOreViewModel
    {
        public DipendenteElencoDTO Persona { get; set; }
        public RiepilogoOreDTO Ore { get; set; }
    }

    public class RiepilogoIndividualeOreViewModel
    {
        public string NomeCompleto { get; set; }
        public TipoContratto Contratto { get; set; }
        public DateOnly Lunedi { get; set; }
        public DateOnly Domenica { get; set; }
        public DateOnly DataRiferimento { get; set; }
        public RiepilogoOreDTO Ore { get; set; }
        public IReadOnlyList<TurnoRiepilogoOreDTO> Turni { get; set; }

        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniSettimana => Turni.Where(t => t.Data >= Lunedi && t.Data <= Domenica).ToArray();
        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniMese => Turni.Where(t => t.Data.Year == DataRiferimento.Year && t.Data.Month == DataRiferimento.Month).ToArray();
        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniAnno => Turni.Where(t => t.Data.Year == DataRiferimento.Year).ToArray();
        public static int Giornate(IReadOnlyList<TurnoRiepilogoOreDTO> turni) =>
            turni.Where(t => t.Stato != StatoTurnoRiepilogo.NonSvolto).Select(t => t.Data).Distinct().Count();
    }

    public class OreIndexViewModel
    {
        public string Ricerca { get; set; }
        public TipoContratto? TipoContratto { get; set; }
        public bool ViciniAlLimite { get; set; }
        public DateOnly Lunedi { get; set; }
        public DateOnly Domenica { get; set; }
        public DateOnly DataRiferimento { get; set; }
        public int Pagina { get; set; }
        public int NumeroPagine { get; set; }
        public int Totale { get; set; }
        public IReadOnlyList<RigaOreViewModel> Righe { get; set; }
        public IReadOnlyDictionary<DateOnly, List<AssenzaDelGiornoDTO>> Assenze { get; set; }

        public static DateOnly UltimaDomenica { get; } =
            DateOnly.MaxValue.InizioSettimana().AddDays(-1);

        public RiepilogoIndividualeOreViewModel Riepilogo { get; set; }

        public Dictionary<string, string> Parametri(DateOnly settimana, int pagina) => new()
        {
            ["ricerca"] = Ricerca,
            ["tipoContratto"] = TipoContratto?.ToString(),
            ["viciniAlLimite"] = ViciniAlLimite ? "true" : null,
            ["settimana"] = settimana.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["pagina"] = pagina.ToString(CultureInfo.InvariantCulture)
        };
    }
}
