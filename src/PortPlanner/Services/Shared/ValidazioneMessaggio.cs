using System;

namespace PortPlanner.Services.Shared
{
    // Verifica i campi condivisi dagli avvisi e dalle notifiche.
    internal static class ValidazioneMessaggio
    {
        public static void Verifica<TTipo>(string titolo, string dettaglio, string link, TTipo tipo)
            where TTipo : struct, Enum
        {
            if (string.IsNullOrWhiteSpace(titolo))
                throw new InvalidOperationException("Il titolo è obbligatorio.");
            if (titolo.Length > 120)
                throw new InvalidOperationException("Il titolo non può superare 120 caratteri.");
            if (dettaglio?.Length > 500)
                throw new InvalidOperationException("Il dettaglio non può superare 500 caratteri.");
            if (link != null && (link.StartsWith("/", StringComparison.Ordinal) == false
                || link.StartsWith("//", StringComparison.Ordinal)))
                throw new InvalidOperationException("Il collegamento deve essere un percorso relativo che inizia con '/'.");
            if (Enum.IsDefined(tipo) == false)
                throw new InvalidOperationException("Il tipo del messaggio non è valido.");
        }
    }
}
