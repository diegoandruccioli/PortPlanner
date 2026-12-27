using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    // La Live home del supervisore: Vista Live di oggi e griglia dei prossimi giorni.
    [TypeScriptModule("Supervisore.Home.Server")]
    public class IndexViewModel
    {
        public string UrlDati { get; set; }
        public List<SitoAdessoViewModel> SitiAdesso { get; set; }
        public PeriodoGrigliaViewModel Griglia { get; set; }

        // Le finestre aperte sopra la Home: le disegna il server, non stanno nel JSON della pagina.
        [JsonIgnore]
        public GestioneBarcaDTO GestioneBarca { get; set; }

        [JsonIgnore]
        public LiveSitoViewModel LiveSito { get; set; }

        // Gli indirizzi arrivano da fuori, così il modello si prova senza avviare l'app.
        // La finestra deve partire da oggi: la Vista Live legge il primo giorno.
        public void SetGriglia(GrigliaDTO griglia, DateOnly oggi,
            Func<Guid, DateOnly, string> urlGiorno, Func<Guid, string> urlBarca, Func<Guid, string> urlSito)
        {
            Griglia = Periodo(griglia, oggi, urlGiorno, urlBarca);

            SitiAdesso = griglia.Siti.Select(sito => new SitoAdessoViewModel
            {
                Sito = sito.Nome,
                Barca = sito.Barche.SingleOrDefault(b => b.Id == sito.Giorni[0].BarcaId)?.Nome,
                Url = urlSito(sito.Id)
            }).ToList();
        }

        private static PeriodoGrigliaViewModel Periodo(GrigliaDTO griglia, DateOnly oggi,
            Func<Guid, DateOnly, string> urlGiorno, Func<Guid, string> urlBarca) => new()
        {
            Periodo = GrigliaViewModel.Periodo(griglia),
            Colonne = GrigliaViewModel.Colonne(griglia, oggi),
            Righe = griglia.Siti.Select(sito => new RigaGrigliaViewModel
            {
                Nome = sito.Nome,
                Barre = GrigliaViewModel.Barre(sito, urlBarca),
                Celle = sito.Giorni.Select(giorno => Cella(sito, giorno, urlGiorno)).ToList()
            }).ToList()
        };

        private static CellaGrigliaViewModel Cella(SitoGrigliaDTO sito, GiornoSitoDTO giorno, Func<Guid, DateOnly, string> urlGiorno)
        {
            var dove = $"{sito.Nome}, {GrigliaViewModel.Etichetta(giorno.Data)}";

            if (giorno.BarcaId is not { } barcaId)
                return new CellaGrigliaViewModel { Descrizione = $"{dove}: sito libero" };

            var barca = sito.Barche.Single(b => b.Id == barcaId).Nome;
            var team = giorno.NumeroTeam == 0 ? "nessun team" : $"{giorno.NumeroTeam} team";

            return new CellaGrigliaViewModel
            {
                Url = urlGiorno(barcaId, giorno.Data),
                Evidenziata = giorno.NumeroTeam > 0,
                NumeroTeam = giorno.NumeroTeam,
                CapogruppoAssente = giorno.TeamCapogruppoAssente.Count == 0
                    ? null
                    : $"Capogruppo assente: {string.Join(", ", giorno.TeamCapogruppoAssente)}",
                Descrizione = $"{dove}, {barca}: {team}"
            };
        }

        // Il JSON finisce dentro un tag script: i caratteri dell'HTML vanno scritti come codici.
        public string ToJson() => JsonPerPagina.Serializza(this);
    }

    [TypeScriptModule("Supervisore.Home.Server")]
    public class SitoAdessoViewModel
    {
        public string Sito { get; set; }

        // Vuoto se oggi il sito è libero.
        public string Barca { get; set; }

        public string Url { get; set; }
    }
}
