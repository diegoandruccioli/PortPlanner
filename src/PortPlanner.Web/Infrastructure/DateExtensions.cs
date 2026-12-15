using System;
using System.Globalization;

namespace PortPlanner.Web.Infrastructure
{
    // Come si scrivono i giorni nelle pagine.
    public static class DateExtensions
    {
        private static readonly CultureInfo Italiano = CultureInfo.GetCultureInfo("it-IT");

        // Nell'indirizzo di una pagina: "2026-11-17".
        public static string PerIndirizzo(this DateOnly data) => data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // In un titolo: "Mar 17 nov 2026".
        public static string PerTitolo(this DateOnly data)
        {
            var testo = data.ToString("ddd d MMM yyyy", Italiano);

            return char.ToUpper(testo[0], Italiano) + testo[1..];
        }

        // Di un avviso o di una notifica: "Oggi 09:05", "Ieri 23:40", altrimenti "mar 17 nov 14:30".
        public static string FormattaIstante(this DateTimeOffset istante, DateOnly oggi)
        {
            var locale = istante.ToLocalTime();
            var data = DateOnly.FromDateTime(locale.Date);
            if (data == oggi)
                return $"Oggi {locale:HH:mm}";
            if (data == oggi.AddDays(-1))
                return $"Ieri {locale:HH:mm}";
            return locale.ToString("ddd d MMM HH:mm", Italiano);
        }
    }
}
