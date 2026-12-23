using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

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
    public class SegmentoPianificazioneDTO
    {
        public Slot Slot { get; set; }
        public StatoSegmento Stato { get; set; }
        public string AltroTeam { get; set; }
        public List<string> Anomalie { get; set; }
    }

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

            bool GestitaDalTeam(Barca b) => Gestita(b, qry.TeamId, conArchiviati: false);

            SegmentoPianificazioneDTO Segmento(Barca barca, DateOnly data, Slot slot)
            {
                var assegnazione = barca?.AssegnazioniTeam.SingleOrDefault(x => x.Data == data && x.Slot == slot);
                var bloccato = barca?.SlotNonLavorativi.Any(x => x.Data == data && x.Slot == slot) == true;
                // Uno slot già iniziato non si sceglie più.
                var iniziato = RichiesteTempo.InizioSlot(data, slot) <= qry.Istante;

                var (stato, altroTeam) = SegmentoDelTeam(qry.TeamId, barca != null && GestitaDalTeam(barca), assegnazione, bloccato, iniziato);

                // Le anomalie sono solo quelle degli slot propri.
                var anomalieDelloSlot = stato is StatoSegmento.Scelto or StatoSegmento.Imposto
                    ? anomalie.GetValueOrDefault((barca.Id, data, slot)) ?? new List<string>()
                    : new List<string>();
                return new SegmentoPianificazioneDTO
                {
                    Slot = slot,
                    Stato = stato,
                    AltroTeam = altroTeam,
                    Anomalie = anomalieDelloSlot
                };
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
                        Barche = delSito.Select(b => new BarcaCapogruppoDTO
                        {
                            Id = b.Id,
                            Nome = b.Nome,
                            Arrivo = b.Arrivo,
                            Partenza = b.Partenza,
                            GestitaDalTeam = GestitaDalTeam(b)
                        }).ToList(),
                        Giorni = giorni.Select(data =>
                        {
                            // Su un sito c'è al massimo una barca al giorno.
                            var barca = BarcaDelGiorno(delSito, data);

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

        // Le anomalie dei soli turni del team: degli altri team non si legge nemmeno una persona.
        private async Task<Dictionary<(Guid BarcaId, DateOnly Data, Slot Slot), List<string>>> AnomalieDelTeam(Guid teamId, DateOnly da, DateOnly a)
        {
            var assegnazioni = await ConPersoneDelTurno(_dbContext.AssegnazioniTeam
                .AsNoTracking()
                .Where(x => x.TeamId == teamId && x.Data >= da && x.Data <= a))
                .ToListAsync();

            if (assegnazioni.Count == 0)
                return new();

            var vincoli = await Vincoli(da, a);

            return assegnazioni.ToDictionary(
                x => (x.BarcaId, x.Data, x.Slot),
                x => AnomalieConNome(AnomaliePersone(x, vincoli)));
        }
    }
}
