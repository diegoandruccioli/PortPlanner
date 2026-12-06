using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Services.Pianificazione
{
    // La Pianificazione del capogruppo: i giorni da una data qualsiasi, anche passata, con la sola programmazione del suo team.
    // Data e ora arrivano dal chiamante e devono riferirsi allo stesso momento.
    public class PianificazioneCapogruppoQuery
    {
        public Guid TeamId { get; set; }
        public DateOnly Da { get; set; }
        public int Giorni { get; set; }
        public DateTimeOffset Istante { get; set; }

        // Le anomalie costano altre letture: le chiede solo chi le mostra.
        public bool ConAnomalie { get; set; }
    }

    public class PianificazioneCapogruppoDTO
    {
        public List<DateOnly> Giorni { get; set; }

        // Nell'ordine delle schermate.
        public List<SitoPianificazioneCapogruppoDTO> Siti { get; set; }
    }

    public class SitoPianificazioneCapogruppoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }

        // Le barche che toccano la finestra, in ordine di arrivo, con le loro date vere.
        public List<BarcaCapogruppoDTO> Barche { get; set; }

        // Uno per ogni giorno della finestra.
        public List<GiornoPianificazioneCapogruppoDTO> Giorni { get; set; }
    }

    public class GiornoPianificazioneCapogruppoDTO
    {
        public DateOnly Data { get; set; }

        // Vuoto se quel giorno il sito è libero.
        public Guid? BarcaId { get; set; }

        // Sempre quattro, nell'ordine della giornata.
        public List<SegmentoPianificazioneDTO> Segmenti { get; set; }
    }

    // Di un altro team si conosce solo il nome, e solo sulle barche gestite.
    // Le anomalie sono solo quelle delle persone del team, e solo sugli slot scelti o imposti.
    public record SegmentoPianificazioneDTO(Slot Slot, StatoSegmento Stato, string AltroTeam, List<string> Anomalie);

    public partial class PianificazioneService
    {
        public async Task<PianificazioneCapogruppoDTO> Query(PianificazioneCapogruppoQuery qry)
        {
            if (qry.Giorni < 1)
                throw new ArgumentOutOfRangeException(nameof(qry), "La pianificazione ha almeno un giorno.");

            var da = qry.Da;
            var a = da.AddDays(qry.Giorni - 1);
            var giorni = Enumerable.Range(0, qry.Giorni).Select(i => da.AddDays(i)).ToList();

            var siti = await _dbContext.Siti.AsNoTracking().OrderBy(s => s.Ordine).ToListAsync();

            var barche = await _dbContext.Barche.AsNoTracking()
                .Where(b => b.Arrivo <= a && b.Partenza >= da)
                .Include(b => b.Gestione).ThenInclude(g => g.TeamGestore)
                .Include(b => b.SlotNonLavorativi)
                .Include(b => b.AssegnazioniTeam).ThenInclude(x => x.Team)
                .OrderBy(b => b.Arrivo)
                .ToListAsync();

            var anomalie = qry.ConAnomalie
                ? await AnomalieDelTeam(qry.TeamId, da, a)
                : new Dictionary<(Guid, DateOnly, Slot), List<string>>();

            bool Gestita(Barca b) => b.Gestione?.TeamGestoreId == qry.TeamId && b.Gestione.TeamGestore.DataArchiviazione == null;

            SegmentoPianificazioneDTO Segmento(Barca barca, DateOnly data, Slot slot)
            {
                var assegnazione = barca?.AssegnazioniTeam.SingleOrDefault(x => x.Data == data && x.Slot == slot);

                // L'assegnazione vince sul blocco.
                if (assegnazione?.TeamId == qry.TeamId)
                {
                    return new SegmentoPianificazioneDTO(slot,
                        assegnazione.Origine == OrigineAssegnazione.Supervisore ? StatoSegmento.Imposto : StatoSegmento.Scelto,
                        null,
                        anomalie.GetValueOrDefault((barca.Id, data, slot)) ?? new List<string>());
                }

                if (barca == null || Gestita(barca) == false)
                    return Senza(slot, StatoSegmento.Vuoto);

                if (assegnazione != null)
                    return new SegmentoPianificazioneDTO(slot, StatoSegmento.AltroTeam, assegnazione.Team.Nome, new List<string>());

                if (barca.SlotNonLavorativi.Any(x => x.Data == data && x.Slot == slot))
                    return Senza(slot, StatoSegmento.NonLavorativo);

                // Uno slot già iniziato non si sceglie più.
                var iniziato = RichiesteTempo.InizioSlot(data, slot) <= qry.Istante;
                return Senza(slot, iniziato ? StatoSegmento.Vuoto : StatoSegmento.DaScegliere);
            }

            return new PianificazioneCapogruppoDTO
            {
                Giorni = giorni,
                Siti = siti.Select(sito =>
                {
                    var delSito = barche.Where(b => b.SitoId == sito.Id).ToList();

                    return new SitoPianificazioneCapogruppoDTO
                    {
                        Id = sito.Id,
                        Nome = sito.Nome,
                        Barche = delSito.Select(b => new BarcaCapogruppoDTO(b.Id, b.Nome, b.Arrivo, b.Partenza, Gestita(b))).ToList(),
                        Giorni = giorni.Select(data =>
                        {
                            // Su un sito c'è al massimo una barca al giorno.
                            var barca = delSito.SingleOrDefault(b => b.Arrivo <= data && data <= b.Partenza);

                            return new GiornoPianificazioneCapogruppoDTO
                            {
                                Data = data,
                                BarcaId = barca?.Id,
                                Segmenti = Enum.GetValues<Slot>().Select(s => Segmento(barca, data, s)).ToList()
                            };
                        }).ToList()
                    };
                }).ToList()
            };
        }

        private static SegmentoPianificazioneDTO Senza(Slot slot, StatoSegmento stato) =>
            new(slot, stato, null, new List<string>());

        // Le anomalie dei soli turni del team: degli altri team non si legge nemmeno una persona.
        private async Task<Dictionary<(Guid BarcaId, DateOnly Data, Slot Slot), List<string>>> AnomalieDelTeam(Guid teamId, DateOnly da, DateOnly a)
        {
            var assegnazioni = await _dbContext.AssegnazioniTeam
                .AsNoTracking()
                .Where(x => x.TeamId == teamId && x.Data >= da && x.Data <= a)
                .Include(x => x.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Utente)
                .Include(x => x.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Patenti)
                .Include(x => x.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Ruoli)
                .ToListAsync();

            if (assegnazioni.Count == 0)
                return new();

            var vincoli = await Vincoli(da, a);

            var assentiPerGiorno = (await _assenze.Query(new AssenzeDelPeriodoQuery { Dal = da, Al = a }))
                .ToDictionary(g => g.Key, g => g.Value.ToDictionary(x => x.DipendenteId));

            return assegnazioni.ToDictionary(
                x => (x.BarcaId, x.Data, x.Slot),
                x => AnomalieConNome(AnomaliePersone(x, assentiPerGiorno[x.Data], vincoli)));
        }
    }
}
