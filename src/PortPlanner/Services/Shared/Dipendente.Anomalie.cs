using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Shared
{
    // I problemi sui dati di una persona che le schermate segnalano con il badge "Anomalia".
    public static class AnomalieDipendente
    {
        // Patenti scadute o in scadenza e contratto scaduto o non ancora iniziato alla data indicata,
        // scelta da chi chiama. Servono le Patenti caricate.
        public static List<string> AnomalieAnagraficheAl(this Dipendente dipendente, DateOnly data)
        {
            var anomalie = dipendente.AnomalieDiPatenteAl(data);

            if (dipendente.ContrattoScadutoAl(data))
                anomalie.Add(ContrattoDiLavoro.TestoScaduto(dipendente.DataFineContratto.Value));
            if (dipendente.ContrattoNonIniziatoAl(data))
                anomalie.Add(ContrattoDiLavoro.TestoNonIniziato(dipendente.DataInizioContratto));

            return anomalie;
        }

        // Solo le patenti scadute o in scadenza. Servono le Patenti caricate.
        public static List<string> AnomalieDiPatenteAl(this Dipendente dipendente, DateOnly data) =>
            dipendente.Patenti
                .Select(p => (Patente: p, Stato: p.StatoAl(data)))
                .Where(x => x.Stato != StatoPatente.Valida)
                .OrderBy(x => x.Patente.Tipo)
                .Select(x => $"Patente {Nome(x.Patente.Tipo)} {(x.Stato == StatoPatente.Scaduta ? "scaduta" : "in scadenza")} il {x.Patente.Scadenza.GiornoMese()}")
                .ToList();

        public static bool ContrattoScadutoAl(this Dipendente dipendente, DateOnly data) =>
            ContrattoDiLavoro.ScadutoAl(dipendente.DataFineContratto, data);

        public static bool ContrattoNonIniziatoAl(this Dipendente dipendente, DateOnly data) =>
            ContrattoDiLavoro.NonIniziatoAl(dipendente.DataInizioContratto, data);

        // Chi fa il gruista o il mulettista senza avere quella patente. Se la patente c'è ma è scaduta
        // lo dice già l'anomalia anagrafica, quindi qui non si ripete. Vuoto se va tutto bene.
        public static string AnomaliaDiRuolo(this Dipendente dipendente, Ruolo ruolo)
        {
            var richiesta = ruolo.PatenteRichiesta();

            if (richiesta == null || dipendente.Patenti.Any(p => p.Tipo == richiesta))
                return null;

            return $"Assegnato come {ruolo.ToString().ToLowerInvariant()} senza patente {Nome(richiesta.Value)}";
        }

        // La patente che serve per un ruolo, vuota per l'operaio.
        public static TipoPatente? PatenteRichiesta(this Ruolo ruolo) => ruolo switch
        {
            Ruolo.Gruista => TipoPatente.Gru,
            Ruolo.Muletista => TipoPatente.Muletto,
            _ => null
        };

        // L'operaio lo può fare chiunque. Servono i Ruoli caricati.
        public static bool PuoFare(this Dipendente dipendente, Ruolo ruolo) =>
            ruolo == Ruolo.Operaio
            || dipendente.RuoloPrincipale == ruolo
            || dipendente.Ruoli.Any(r => r.Ruolo == ruolo);

        // Chi è stato messo in un ruolo che non è tra le sue competenze. Vuoto se va tutto bene.
        public static string AnomaliaDiCompetenza(this Dipendente dipendente, Ruolo ruolo) =>
            dipendente.PuoFare(ruolo) ? null : $"Il ruolo di {ruolo.ToString().ToLowerInvariant()} non è tra le sue competenze";

        // L'anomalia dell'assegnazione in una sola frase: se mancano sia la competenza sia la patente
        // non si ripete due volte la stessa cosa. Servono Ruoli e Patenti caricati.
        public static string AnomaliaDiAssegnazione(this Dipendente dipendente, Ruolo ruolo)
        {
            var diPatente = dipendente.AnomaliaDiRuolo(ruolo);
            var diCompetenza = dipendente.AnomaliaDiCompetenza(ruolo);
            if (diPatente == null || diCompetenza == null)
                return diPatente ?? diCompetenza;

            return $"Assegnato come {ruolo.ToString().ToLowerInvariant()} senza competenza né patente {Nome(ruolo.PatenteRichiesta().Value)}";
        }

        // Tutte le anomalie di chi lavora in un turno con quel ruolo: prima quelle anagrafiche, poi quella
        // dell'assegnazione. Servono Ruoli e Patenti caricati.
        public static List<string> AnomalieDiTurno(this Dipendente dipendente, Ruolo ruolo, DateOnly data)
        {
            var anomalie = dipendente.AnomalieAnagraficheAl(data);
            var diAssegnazione = dipendente.AnomaliaDiAssegnazione(ruolo);
            if (diAssegnazione != null)
                anomalie.Add(diAssegnazione);

            return anomalie;
        }

        // Come AnomalieDiTurno ma senza il contratto scaduto o non iniziato: quello lo dà ValidazioneService
        // insieme alle assenze, e comparirebbe due volte.
        public static List<string> AnomalieDiTurnoSenzaContratto(this Dipendente dipendente, Ruolo ruolo, DateOnly data)
        {
            var anomalie = dipendente.AnomalieDiPatenteAl(data);
            var diAssegnazione = dipendente.AnomaliaDiAssegnazione(ruolo);
            if (diAssegnazione != null)
                anomalie.Add(diAssegnazione);

            return anomalie;
        }

        private static string Nome(TipoPatente tipo) => tipo.ToString().ToLowerInvariant();
    }
}
