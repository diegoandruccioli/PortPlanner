using Microsoft.AspNetCore.Http;
using PortPlanner.Web.Areas.Capogruppo;

namespace PortPlanner.Web.Infrastructure
{
    // Da quale griglia si è entrati nelle pagine di dettaglio, per far tornare lì il link "indietro".
    // Viaggia nell'indirizzo, così vale anche dopo un ricaricamento e con più schede aperte.
    public static class Provenienza
    {
        public const string Parametro = "da";
        public const string Pianificazione = "pianificazione";
        public const string GestioneBarca = "barca";

        // Solo i valori conosciuti: tutto il resto vale come Home e non finisce negli indirizzi.
        public static string Leggi(string valore) => valore == Pianificazione ? Pianificazione : null;

        // La pagina a cui torna il link: il nome è anche quello del controller.
        public static string PaginaDiRitorno(string valore) => Leggi(valore) == null ? "Home" : "Pianificazione";

        public static string PeriodoPianificazione(HttpRequest richiesta) =>
            PianificazioneViewModel.Inizio(richiesta.Query[PianificazioneViewModel.ParametroPeriodo], Orologio.Oggi)
                .PerIndirizzo();
    }
}
