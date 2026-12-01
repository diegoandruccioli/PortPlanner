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
    }
}
