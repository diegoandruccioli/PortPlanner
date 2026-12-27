using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PeriodoPianificazione = PortPlanner.Web.Areas.Capogruppo.PianificazioneViewModel;

namespace PortPlanner.Web.Areas.Supervisore
{
    // La Pianificazione: 31 giorni di tutti i siti, slot per slot. La disegna il componente pp-pianificazione.
    public class PianificazioneViewModel
    {
        // Il primo giorno chiesto nell'indirizzo, così com'è arrivato.
        [JsonIgnore]
        public string Dal { get; set; }

        public string Periodo { get; set; }
        public List<ColonnaGrigliaViewModel> Colonne { get; set; }
        public List<SitoPianificazioneViewModel> Siti { get; set; }

        // Le voci del menu "Team": quelli che hanno almeno un turno nel periodo.
        public List<VoceTeamViewModel> Team { get; set; }

        public GrigliaQuery ToGrigliaQuery(DateOnly oggi) => new()
        {
            Da = PeriodoPianificazione.Inizio(Dal, oggi),
            Giorni = GrigliaViewModel.GiorniPianificazione,
            ConAnomalie = true
        };

        // Gli indirizzi arrivano da fuori, così il modello si prova senza avviare l'app.
        public void SetGriglia(GrigliaDTO griglia, DateOnly oggi,
            Func<Guid, DateOnly, string> urlGiorno, Func<Guid, string> urlBarca)
        {
            Periodo = GrigliaViewModel.Periodo(griglia);
            Colonne = GrigliaViewModel.Colonne(griglia, oggi);
            Team = griglia.Siti.SelectMany(s => s.Giorni).SelectMany(g => g.Slot)
                .Where(s => s.TeamId != null)
                .GroupBy(s => s.TeamId.Value)
                .Select(g => new VoceTeamViewModel { Id = g.Key, Nome = g.First().TeamNome })
                .OrderBy(v => v.Nome.Length).ThenBy(v => v.Nome)
                .ToList();
            Siti = griglia.Siti.Select(sito => new SitoPianificazioneViewModel
            {
                Nome = sito.Nome,
                Barre = GrigliaViewModel.Barre(sito, urlBarca),
                Righe = Enum.GetValues<Slot>().Select(slot => new RigaSlotViewModel
                {
                    Orario = GrigliaViewModel.Fascia(slot),
                    Celle = sito.Giorni.Select(giorno => Cella(sito, giorno, slot, urlGiorno)).ToList()
                }).ToList()
            }).ToList();
        }

        private static CellaSlotViewModel Cella(SitoGrigliaDTO sito, GiornoSitoDTO giorno, Slot slot,
            Func<Guid, DateOnly, string> urlGiorno)
        {
            var dati = giorno.Slot.Single(s => s.Slot == slot);
            var dove = GrigliaViewModel.Dove(sito.Nome, giorno.Data, slot);

            if (giorno.BarcaId is not { } barcaId)
                return new CellaSlotViewModel { Descrizione = $"{dove}: sito libero", Anomalie = new() };

            var barca = sito.Barche.Single(b => b.Id == barcaId).Nome;
            var daSupervisore = dati.Origine == OrigineAssegnazione.Supervisore;

            var stato = new List<string> { dati.TeamNome ?? (dati.NonLavorativo ? "non lavorativo" : "nessun team") };
            if (daSupervisore) stato.Add("assegnato dal supervisore");
            if (dati.TeamNome != null && dati.NonLavorativo) stato.Add("slot non lavorativo");
            if (dati.Anomalie.Count > 0) stato.Add($"anomalie: {string.Join("; ", dati.Anomalie)}");

            return new CellaSlotViewModel
            {
                Url = urlGiorno(barcaId, giorno.Data),
                Team = Sigla(dati.TeamNome),
                TeamId = dati.TeamId,
                DaSupervisore = daSupervisore,
                NonLavorativo = dati.NonLavorativo,
                Anomalie = dati.Anomalie,
                Descrizione = $"{dove}, {barca}: {string.Join(", ", stato)}"
            };
        }

        // Le celle sono strette: "Team 2" diventa "T2". Un nome diverso resta intero e la cella lo tronca.
        private static string Sigla(string team) =>
            team != null && team.StartsWith("Team ") ? $"T{team["Team ".Length..]}" : team;

        public string ToJson() => JsonPerPagina.Serializza(this);
    }

    public class VoceTeamViewModel
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
    }

    public class SitoPianificazioneViewModel
    {
        public string Nome { get; set; }
        public List<BarraGrigliaViewModel> Barre { get; set; }

        // Sempre quattro, nell'ordine della giornata.
        public List<RigaSlotViewModel> Righe { get; set; }
    }

    public class RigaSlotViewModel
    {
        public string Orario { get; set; }

        // Una per colonna.
        public List<CellaSlotViewModel> Celle { get; set; }
    }

    public class CellaSlotViewModel
    {
        // Vuoto se quel giorno il sito è libero.
        public string Url { get; set; }

        // La sigla del team, vuota se lo slot non ne ha.
        public string Team { get; set; }

        // Confrontato con il filtro.
        public Guid? TeamId { get; set; }

        public bool DaSupervisore { get; set; }
        public bool NonLavorativo { get; set; }
        public List<string> Anomalie { get; set; }

        // Il testo letto da chi non vede la griglia.
        public string Descrizione { get; set; }
    }
}
