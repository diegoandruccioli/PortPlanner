using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Come si chiama uno slot nelle pagine del capogruppo (Home e Pianificazione): codice per lo stile, testo e sigla.
    // Sta in un posto solo, così un testo non si cambia in due file.
    public static class TestiStatoSlot
    {
        // Per esempio "da-scegliere": è la classe di stile dello slot.
        public static string Codice(StatoSegmento stato) => stato switch
        {
            StatoSegmento.Scelto => "scelto",
            StatoSegmento.Imposto => "imposto",
            StatoSegmento.DaScegliere => "da-scegliere",
            StatoSegmento.NonLavorativo => "non-lavorativo",
            StatoSegmento.AltroTeam => "altro-team",
            _ => "vuoto"
        };

        // "altroTeam" serve solo per gli slot occupati da un altro team.
        public static string Testo(StatoSegmento stato, string altroTeam) => stato switch
        {
            StatoSegmento.Scelto => "lavori, scelto da te",
            StatoSegmento.Imposto => "imposto dal supervisore",
            StatoSegmento.DaScegliere => "da scegliere",
            StatoSegmento.NonLavorativo => "non lavori",
            StatoSegmento.AltroTeam => $"occupato dal {altroTeam}",
            _ => "niente per il tuo team"
        };

        // Le celle sono strette: "Team 2" diventa "T2".
        public static string Sigla(string team) =>
            team != null && team.StartsWith("Team ") ? $"T{team["Team ".Length..]}" : team;
    }
}
