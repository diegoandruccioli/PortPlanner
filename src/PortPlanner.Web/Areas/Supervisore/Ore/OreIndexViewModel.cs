using System;
using System.Collections.Generic;
using System.Globalization;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Web.Areas.Supervisore
{
    public record RigaOreViewModel(DipendenteElencoDTO Persona, RiepilogoOreDTO Ore);

    public record OreIndexViewModel(string Ricerca, TipoContratto? TipoContratto, bool ViciniAlLimite,
        DateOnly Lunedi, DateOnly Domenica, int Pagina, int NumeroPagine, int Totale,
        IReadOnlyList<RigaOreViewModel> Righe, IReadOnlyDictionary<DateOnly, List<AssenzaDelGiornoDTO>> Assenze)
    {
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
