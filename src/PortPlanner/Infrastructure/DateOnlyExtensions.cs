using System;
using System.Globalization;

namespace PortPlanner.Infrastructure
{
    // Le piccole operazioni sulle date che il Core e il Web usano in più punti.
    public static class DateOnlyExtensions
    {
        private static readonly string[] GiorniAbbreviati = { "Dom", "Lun", "Mar", "Mer", "Gio", "Ven", "Sab" };

        private static readonly string[] MesiAbbreviati =
            { "gen", "feb", "mar", "apr", "mag", "giu", "lug", "ago", "set", "ott", "nov", "dic" };

        // La settimana va da lunedì a domenica: la domenica appartiene alla settimana che finisce.
        public static DateOnly InizioSettimana(this DateOnly data) =>
            data.AddDays(-(((int)data.DayOfWeek + 6) % 7));

        // La domenica della settimana di «data».
        public static DateOnly FineSettimana(this DateOnly data) => data.InizioSettimana().AddDays(6);

        // «dd/MM», sempre con la cultura invariante.
        public static string GiornoMese(this DateOnly data) =>
            data.ToString("dd/MM", CultureInfo.InvariantCulture);

        // «Dom», «Lun», ... «Sab».
        public static string AbbreviazioneGiorno(this DateOnly data) => GiorniAbbreviati[(int)data.DayOfWeek];

        // «gen», «feb», ... «dic».
        public static string AbbreviazioneMese(this DateOnly data) => MesiAbbreviati[data.Month - 1];
    }
}
