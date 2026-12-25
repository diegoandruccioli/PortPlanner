using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Web.Areas
{
    // I pezzi della griglia sito per giorno, comuni alle Home e alla Pianificazione. Li disegna il componente pp-griglia.
    // Una griglia pronta da disegnare per un certo numero di giorni.
    [TypeScriptModule("PortPlanner.Griglia.Server")]
    public class PeriodoGrigliaViewModel
    {
        // Primo e ultimo giorno, per esempio "17 nov – 23 nov".
        public string Periodo { get; set; }
        public List<ColonnaGrigliaViewModel> Colonne { get; set; }
        public List<RigaGrigliaViewModel> Righe { get; set; }
    }

    [TypeScriptModule("PortPlanner.Griglia.Server")]
    public class ColonnaGrigliaViewModel
    {
        public string Etichetta { get; set; }
        public bool Oggi { get; set; }

        // Le due righe dell'intestazione quando le colonne sono strette.
        public int Numero { get; set; }
        public string Sigla { get; set; }

        // Sabato, domenica o festivo: la colonna ha lo sfondo dei giorni non feriali.
        public bool NonFeriale { get; set; }

        // Il nome della festa («Natale»), vuoto se non è un festivo. Compare nel tooltip e per i lettori di schermo.
        public string NomeFestivo { get; set; }
    }

    [TypeScriptModule("PortPlanner.Griglia.Server")]
    public class RigaGrigliaViewModel
    {
        public string Nome { get; set; }
        public List<BarraGrigliaViewModel> Barre { get; set; }

        // Una per colonna.
        public List<CellaGrigliaViewModel> Celle { get; set; }
    }

    [TypeScriptModule("PortPlanner.Griglia.Server")]
    public class BarraGrigliaViewModel
    {
        public string Etichetta { get; set; }

        // Colonna di partenza (la prima è 0) e numero di colonne occupate.
        public int Inizio { get; set; }
        public int Durata { get; set; }

        public string Url { get; set; }
    }

    [TypeScriptModule("PortPlanner.Griglia.Server")]
    public class CellaGrigliaViewModel
    {
        // Vuoto se la cella non si può aprire.
        public string Url { get; set; }
        public bool Evidenziata { get; set; }
        public int NumeroTeam { get; set; }

        // La nota del marcatore rosso, per esempio "Capogruppo assente: Team 2". Vuota se non c'è niente da segnalare.
        public string CapogruppoAssente { get; set; }

        // Il testo letto da chi non vede la griglia.
        public string Descrizione { get; set; }
    }

    public static class GrigliaViewModel
    {
        private static readonly CultureInfo Italiano = CultureInfo.GetCultureInfo("it-IT");

        // I giorni della Pianificazione, per il supervisore e per il capogruppo: un mese.
        public const int GiorniPianificazione = 31;

        // Sigla e numero del giorno, per esempio "Mar 17".
        public static string Etichetta(DateOnly data) => $"{Giorno(data)} {data.Day}";

        // L'orario di uno slot, per esempio "6 - 12".
        public static string Fascia(Slot slot) => $"{slot.OraInizio()} - {slot.OraFine()}";

        // Dove sta una cella della Pianificazione, per esempio "Sito 1, Mar 17, 6 - 12".
        public static string Dove(string sito, DateOnly data, Slot slot) => $"{sito}, {Etichetta(data)}, {Fascia(slot)}";

        private static string Giorno(DateOnly data)
        {
            var testo = data.ToString("ddd", Italiano);
            return char.ToUpper(testo[0], Italiano) + testo[1..];
        }

        // Sotto il numero: "Oggi", la sigla del mese il primo giorno del mese, altrimenti il giorno della settimana.
        private static string Sigla(DateOnly data, DateOnly oggi)
        {
            if (data == oggi) return "Oggi";
            return data.Day == 1 ? data.ToString("MMM", Italiano).ToUpper(Italiano) : Giorno(data);
        }

        public static string Periodo(GrigliaDTO griglia) =>
            $"{griglia.Giorni[0].ToString("d MMM", Italiano)} – {griglia.Giorni[^1].ToString("d MMM", Italiano)}";

        public static List<ColonnaGrigliaViewModel> Colonne(GrigliaDTO griglia, DateOnly oggi) =>
            griglia.Giorni.Select(data => new ColonnaGrigliaViewModel
            {
                Etichetta = Etichetta(data),
                Oggi = data == oggi,
                Numero = data.Day,
                Sigla = Sigla(data, oggi),
                NonFeriale = Calendario.ENonFeriale(data),
                NomeFestivo = Calendario.EFestivo(data, out var nome) ? nome : null
            }).ToList();

        // Una barra per barca, dal primo all'ultimo giorno in cui è sul sito dentro la finestra.
        public static List<BarraGrigliaViewModel> Barre(SitoGrigliaDTO sito, Func<Guid, string> url) =>
            sito.Barche.Select(barca => new BarraGrigliaViewModel
            {
                Etichetta = barca.Nome,
                Inizio = sito.Giorni.FindIndex(g => g.BarcaId == barca.Id),
                Durata = sito.Giorni.Count(g => g.BarcaId == barca.Id),
                Url = url(barca.Id)
            }).ToList();
    }
}
