using System;
using System.Collections.Generic;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Web.Areas
{
    public class FiltriRichieste
    {
        public StatoRichiesta Stato { get; set; }
        public GiorniRichieste Giorni { get; set; }
        public string Persona { get; set; }
        public Guid? TeamRichiedente { get; set; }
        public Guid? TeamPersona { get; set; }
        public Guid? Destinatario { get; set; }
    }

    public record RichiestePagina(ElencoRichiesteDTO Elenco, FiltriRichieste Filtri, bool Supervisore)
    {
        public static IReadOnlyList<StatoRichiesta> Schede { get; } = new[]
        {
            StatoRichiesta.InAttesa, StatoRichiesta.Accettata, StatoRichiesta.Rifiutata, StatoRichiesta.Scaduta
        };
    }
}
