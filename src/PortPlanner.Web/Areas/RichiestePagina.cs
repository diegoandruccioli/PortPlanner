using System;
using System.Collections.Generic;
using System.Linq;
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

        // Stato e giorni non validi si correggono qui: la pagina mostra poi i filtri applicati.
        public RichiesteRicevuteQuery ToRichiesteRicevuteQuery(Guid? capogruppoId, DateTimeOffset istante)
        {
            if (!RichiestePagina.Schede.Contains(Stato))
                Stato = StatoRichiesta.InAttesa;
            if (!Enum.IsDefined(Giorni))
                Giorni = GiorniRichieste.Prossimi7;

            return new()
            {
                CapogruppoId = capogruppoId,
                Istante = istante,
                Stato = Stato,
                Giorni = Giorni,
                Persona = Persona,
                TeamRichiedente = TeamRichiedente,
                TeamPersona = TeamPersona,
                Destinatario = Destinatario
            };
        }
    }

    public class RichiestePagina
    {
        public ElencoRichiesteDTO Elenco { get; set; }
        public FiltriRichieste Filtri { get; set; }
        public bool Supervisore { get; set; }

        public static IReadOnlyList<StatoRichiesta> Schede { get; } = new[]
        {
            StatoRichiesta.InAttesa, StatoRichiesta.Accettata, StatoRichiesta.Rifiutata, StatoRichiesta.Scaduta
        };

        public void SetElenco(ElencoRichiesteDTO elenco) => Elenco = elenco;
    }
}
