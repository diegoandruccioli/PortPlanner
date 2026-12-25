using System;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Shared
{
    // Quando un contratto vale e come lo dicono le schermate. Lo usano sia le anomalie dell'anagrafica
    // sia gli avvisi forti della validazione, così le due strade non possono più divergere.
    public static class ContrattoDiLavoro
    {
        // Il giorno di fine il contratto vale ancora. Senza fine non scade mai.
        public static bool ScadutoAl(DateOnly? fine, DateOnly data) => fine < data;

        // Il giorno di inizio il contratto vale già.
        public static bool NonIniziatoAl(DateOnly inizio, DateOnly data) => inizio > data;

        public static string TestoScaduto(DateOnly fine) => $"Contratto scaduto il {fine.GiornoMese()}";

        public static string TestoNonIniziato(DateOnly inizio) => $"Contratto non ancora iniziato: parte il {inizio.GiornoMese()}";
    }
}
