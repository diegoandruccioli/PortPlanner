using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // La barra di una barca nelle griglie del capogruppo (Home e Pianificazione).
    // Rispetto a quella comune ha in più le barche di altri, che sono grigie.
    public class BarraCapogruppoViewModel : BarraGrigliaViewModel
    {
        public bool Secondaria { get; set; }

        // Solo la barca gestita dal team si può aprire; le altre sono grigie.
        // "barcheDeiGiorni" è la barca presente in ogni giorno del sito, nell'ordine della griglia.
        public static BarraCapogruppoViewModel Crea(BarcaCapogruppoDTO barca, List<Guid?> barcheDeiGiorni,
            Func<Guid, string> urlBarca) => new()
        {
            Etichetta = barca.GestitaDalTeam ? $"{barca.Nome} · Gestisci tu" : barca.Nome,
            Inizio = barcheDeiGiorni.FindIndex(id => id == barca.Id),
            Durata = barcheDeiGiorni.Count(id => id == barca.Id),
            Url = barca.GestitaDalTeam ? urlBarca(barca.Id) : null,
            Secondaria = barca.GestitaDalTeam == false
        };
    }
}
