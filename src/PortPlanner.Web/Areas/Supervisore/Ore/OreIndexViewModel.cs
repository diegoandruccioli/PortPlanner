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
    public record RigaOreViewModel(DipendenteElencoDTO Persona, RiepilogoOreDTO Ore);

    public record RiepilogoIndividualeOreViewModel(string NomeCompleto, TipoContratto Contratto,
        DateOnly Lunedi, DateOnly Domenica, DateOnly DataRiferimento, RiepilogoOreDTO Ore, IReadOnlyList<TurnoRiepilogoOreDTO> Turni)
    {
        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniSettimana => Turni.Where(t => t.Data >= Lunedi && t.Data <= Domenica).ToArray();
        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniMese => Turni.Where(t => t.Data.Year == DataRiferimento.Year && t.Data.Month == DataRiferimento.Month).ToArray();
        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniAnno => Turni.Where(t => t.Data.Year == DataRiferimento.Year).ToArray();
        public static int Giornate(IReadOnlyList<TurnoRiepilogoOreDTO> turni) =>
            turni.Where(t => t.Stato != StatoTurnoRiepilogo.NonSvolto).Select(t => t.Data).Distinct().Count();
    }

    public record OreIndexViewModel(string Ricerca, TipoContratto? TipoContratto, bool ViciniAlLimite,
        DateOnly Lunedi, DateOnly Domenica, DateOnly DataRiferimento, int Pagina, int NumeroPagine, int Totale,
        IReadOnlyList<RigaOreViewModel> Righe, IReadOnlyDictionary<DateOnly, List<AssenzaDelGiornoDTO>> Assenze)
    {
        public static DateOnly UltimaDomenica { get; } =
            DateOnly.MaxValue.InizioSettimana().AddDays(-1);

        public RiepilogoIndividualeOreViewModel Riepilogo { get; init; }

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
