using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Pianificazione
{
    // Tutti i siti, un giorno dopo l'altro a partire da una data: la base delle griglie delle Home e della Pianificazione.
    public class GrigliaQuery
    {
        public DateOnly Da { get; set; }
        public int Giorni { get; set; }

        // Le anomalie costano altre letture: le chiede solo chi le mostra.
        public bool ConAnomalie { get; set; }

        // Chiede quali team hanno il capogruppo assente nel giorno: la Home del supervisore li segnala.
        public bool ConCapogruppiAssenti { get; set; }
    }

    public class GrigliaDTO
    {
        public List<DateOnly> Giorni { get; set; }

        // Nell'ordine delle schermate.
        public List<SitoGrigliaDTO> Siti { get; set; }
    }

    public class SitoGrigliaDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }

        // Le barche che toccano la finestra, in ordine di arrivo e con le loro date vere,
        // che possono cadere prima o dopo la finestra.
        public List<BarcaGrigliaDTO> Barche { get; set; }

        // Uno per ogni giorno della finestra.
        public List<GiornoSitoDTO> Giorni { get; set; }
    }

    public class BarcaGrigliaDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public DateOnly Arrivo { get; set; }
        public DateOnly Partenza { get; set; }

        // Vuoto se nessun team gestisce la barca.
        public Guid? TeamGestoreId { get; set; }
    }

    public class GiornoSitoDTO
    {
        public DateOnly Data { get; set; }

        // Vuoto se quel giorno il sito è libero.
        public Guid? BarcaId { get; set; }

        // Team diversi che lavorano nel giorno: lo stesso team in più slot conta una volta.
        public int NumeroTeam { get; set; }

        // I team di quel giorno il cui capogruppo ha un'assenza approvata, in ordine di nome.
        // Vuoto se non sono stati chiesti (ConCapogruppiAssenti).
        public List<string> TeamCapogruppoAssente { get; set; } = new();

        // Sempre quattro, nell'ordine della giornata.
        public List<SlotGrigliaDTO> Slot { get; set; }
    }

    public class SlotGrigliaDTO
    {
        public Slot Slot { get; set; }

        // Vuoti se nello slot non c'è nessun team.
        public Guid? TeamId { get; set; }
        public string TeamNome { get; set; }
        public OrigineAssegnazione? Origine { get; set; }

        // Può essere vero anche con un team: l'inserimento del supervisore vince e il blocco resta.
        public bool NonLavorativo { get; set; }

        // Persone e vincoli contrattuali del turno, ognuna con il nome di chi riguarda.
        // Vuote se nella query non sono state chieste.
        public List<string> Anomalie { get; set; } = new();
    }

    public partial class PianificazioneService
    {
        public async Task<GrigliaDTO> Query(GrigliaQuery qry)
        {
            if (qry.Giorni < 1)
                throw new ArgumentOutOfRangeException(nameof(qry), "La griglia ha almeno un giorno.");

            var da = qry.Da;
            var a = da.AddDays(qry.Giorni - 1);
            var giorni = Enumerable.Range(0, qry.Giorni).Select(i => da.AddDays(i)).ToList();

            var siti = await _dbContext.Siti.OrderBy(s => s.Ordine).ToListAsync();

            var barche = await _dbContext.Barche
                .Where(b => b.Arrivo <= a && b.Partenza >= da)
                .Include(b => b.Gestione)
                .Include(b => b.SlotNonLavorativi)
                .Include(b => b.AssegnazioniTeam).ThenInclude(x => x.Team)
                .OrderBy(b => b.Arrivo)
                .ToListAsync();

            var griglia = new GrigliaDTO
            {
                Giorni = giorni,
                Siti = siti.Select(sito =>
                {
                    var delSito = barche.Where(b => b.SitoId == sito.Id).ToList();

                    return new SitoGrigliaDTO
                    {
                        Id = sito.Id,
                        Nome = sito.Nome,
                        Barche = delSito.Select(b => new BarcaGrigliaDTO
                        {
                            Id = b.Id,
                            Nome = b.Nome,
                            Arrivo = b.Arrivo,
                            Partenza = b.Partenza,
                            TeamGestoreId = b.Gestione?.TeamGestore?.DataArchiviazione == null ? b.Gestione?.TeamGestoreId : null
                        }).ToList(),
                        Giorni = giorni.Select(data => Giorno(delSito, data)).ToList()
                    };
                }).ToList()
            };

            if (qry.ConAnomalie)
                await AggiungiAnomalie(griglia, da, a);

            if (qry.ConCapogruppiAssenti)
                await AggiungiCapogruppiAssenti(griglia, da, a);

            return griglia;
        }

        // Il capogruppo assente resta il capogruppo: il team lavora comunque e la richiesta passa al supervisore.
        private async Task AggiungiCapogruppiAssenti(GrigliaDTO griglia, DateOnly da, DateOnly a)
        {
            var assenti = await _assenze.Query(new CapogruppiAssentiQuery { Dal = da, Al = a });

            foreach (var sito in griglia.Siti)
            foreach (var giorno in sito.Giorni)
            {
                giorno.TeamCapogruppoAssente = assenti
                    .Where(x => x.SitoId == sito.Id && x.Data == giorno.Data)
                    .Select(x => x.TeamNome)
                    .OrderBy(nome => nome, StringComparer.CurrentCulture)
                    .ToList();
            }
        }

        // Su un sito c'è al massimo una barca al giorno: la partenza di una precede l'arrivo della successiva.
        private static GiornoSitoDTO Giorno(List<Barca> barcheDelSito, DateOnly data)
        {
            var barca = BarcaDelGiorno(barcheDelSito, data);

            var slot = Enum.GetValues<Slot>().Select(s =>
            {
                var assegnazione = barca?.AssegnazioniTeam.SingleOrDefault(x => x.Data == data && x.Slot == s);

                return new SlotGrigliaDTO
                {
                    Slot = s,
                    TeamId = assegnazione?.TeamId,
                    TeamNome = assegnazione?.Team.Nome,
                    Origine = assegnazione?.Origine,
                    NonLavorativo = barca != null && barca.SlotNonLavorativi.Any(x => x.Data == data && x.Slot == s)
                };
            }).ToList();

            return new GiornoSitoDTO
            {
                Data = data,
                BarcaId = barca?.Id,
                NumeroTeam = slot.Where(s => s.TeamId != null).Select(s => s.TeamId).Distinct().Count(),
                Slot = slot
            };
        }
    }
}
