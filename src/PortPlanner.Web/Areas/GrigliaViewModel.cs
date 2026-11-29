using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas
{
    // I pezzi della griglia sito per giorno, comuni alle Home e alla Pianificazione. Li disegna il componente pp-griglia.
    [TypeScriptModule("PortPlanner.Griglia.Server")]
    public class ColonnaGrigliaViewModel
    {
        public string Etichetta { get; set; }
        public bool Oggi { get; set; }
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

        // Il testo letto da chi non vede la griglia.
        public string Descrizione { get; set; }
    }

    public static class GrigliaViewModel
    {
        private static readonly CultureInfo Italiano = CultureInfo.GetCultureInfo("it-IT");

        // Sigla e numero del giorno, per esempio "Mar 17".
        public static string Etichetta(DateOnly data)
        {
            var testo = data.ToString("ddd d", Italiano);
            return char.ToUpper(testo[0], Italiano) + testo[1..];
        }

        public static List<ColonnaGrigliaViewModel> Colonne(GrigliaDTO griglia, DateOnly oggi) =>
            griglia.Giorni.Select(data => new ColonnaGrigliaViewModel { Etichetta = Etichetta(data), Oggi = data == oggi }).ToList();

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
