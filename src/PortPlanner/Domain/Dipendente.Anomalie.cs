using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PortPlanner.Domain
{
    // I problemi sui dati di una persona che le schermate segnalano con il badge "Anomalia".
    public static class AnomalieDipendente
    {
        // Patenti scadute e contratto scaduto o non ancora iniziato alla data indicata.
        // Servono le Patenti caricate.
        public static List<string> AnomalieAnagraficheAl(this Dipendente dipendente, DateOnly data)
        {
            var anomalie = dipendente.Patenti
                .Where(p => p.StatoAl(data) == StatoPatente.Scaduta)
                .OrderBy(p => p.Tipo)
                .Select(p => $"Patente {Nome(p.Tipo)} scaduta il {Giorno(p.Scadenza)}")
                .ToList();

            if (dipendente.DataFineContratto < data)
                anomalie.Add($"Contratto scaduto il {Giorno(dipendente.DataFineContratto.Value)}");
            if (dipendente.DataInizioContratto > data)
                anomalie.Add($"Contratto non ancora iniziato: parte il {Giorno(dipendente.DataInizioContratto)}");

            return anomalie;
        }

        // Chi fa il gruista o il mulettista senza avere quella patente. Se la patente c'è ma è scaduta
        // lo dice già l'anomalia anagrafica, quindi qui non si ripete. Vuoto se va tutto bene.
        public static string AnomaliaDiRuolo(this Dipendente dipendente, Ruolo ruolo)
        {
            TipoPatente? richiesta = ruolo switch
            {
                Ruolo.Gruista => TipoPatente.Gru,
                Ruolo.Muletista => TipoPatente.Muletto,
                _ => null
            };

            if (richiesta == null || dipendente.Patenti.Any(p => p.Tipo == richiesta))
                return null;

            return $"Assegnato come {ruolo.ToString().ToLowerInvariant()} senza patente {Nome(richiesta.Value)}";
        }

        private static string Nome(TipoPatente tipo) => tipo.ToString().ToLowerInvariant();

        private static string Giorno(DateOnly data) => data.ToString("dd/MM", CultureInfo.InvariantCulture);
    }
}
