using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Pianificazione
{
    // La Home del capogruppo: la griglia con la sola programmazione del suo team e i dati dei due riquadri.
    // Data e ora arrivano dal chiamante e devono riferirsi allo stesso momento.
    public class HomeCapogruppoQuery
    {
        public Guid TeamId { get; set; }
        public DateOnly Oggi { get; set; }
        public DateTimeOffset Istante { get; set; }

        // Giorni della griglia, a partire da oggi.
        public int Giorni { get; set; }
    }

    public class HomeCapogruppoDTO
    {
        public List<DateOnly> Giorni { get; set; }

        // Nell'ordine delle schermate.
        public List<SitoCapogruppoDTO> Siti { get; set; }

        // Vuoto se in questo slot il team non lavora.
        public TurnoDelTeamDTO AdessoInTurno { get; set; }

        // Il primo slot non ancora iniziato in cui il team lavora, anche oltre la griglia. Vuoto se non ce ne sono.
        public TurnoDelTeamDTO ProssimoTurno { get; set; }

        // Le barche gestite con slot ancora da scegliere, in ordine di arrivo.
        public List<DaPianificareDTO> DaPianificare { get; set; }
    }

    // Uno slot in cui il team lavora, con tutti i siti su cui è nello stesso momento.
    public class TurnoDelTeamDTO
    {
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public List<PostoDTO> Dove { get; set; }
    }

    public class PostoDTO
    {
        public Guid SitoId { get; set; }
        public string Sito { get; set; }
        public Guid BarcaId { get; set; }
        public string Barca { get; set; }
    }

    // Il conteggio vale per tutta la permanenza della barca, non solo per i giorni della griglia.
    public class DaPianificareDTO
    {
        public Guid BarcaId { get; set; }
        public string Barca { get; set; }
        public string Sito { get; set; }
        public DateOnly Arrivo { get; set; }
        public int SlotDaScegliere { get; set; }
    }

    public class SitoCapogruppoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public bool TeamAlLavoroAdesso { get; set; }

        // Nella griglia il team non gestisce barche e non ha slot su questo sito.
        public bool Attenuata { get; set; }

        // Le barche che toccano la finestra, in ordine di arrivo.
        public List<BarcaCapogruppoDTO> Barche { get; set; }

        // Uno per ogni giorno della finestra.
        public List<GiornoCapogruppoDTO> Giorni { get; set; }
    }

    public class BarcaCapogruppoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public DateOnly Arrivo { get; set; }
        public DateOnly Partenza { get; set; }
        public bool GestitaDalTeam { get; set; }
    }

    public class GiornoCapogruppoDTO
    {
        public DateOnly Data { get; set; }

        // Vuoto se quel giorno il sito è libero.
        public Guid? BarcaId { get; set; }

        // Sempre quattro, nell'ordine della giornata.
        public List<SegmentoDTO> Segmenti { get; set; }
    }

    public enum StatoSegmento
    {
        // Niente da mostrare al team.
        Vuoto,
        Scelto,
        Imposto,
        // Solo sulle barche gestite.
        DaScegliere,
        NonLavorativo,
        AltroTeam
    }

    // Di un altro team si conosce solo il nome, e solo sulle barche gestite.
    public class SegmentoDTO
    {
        public Slot Slot { get; set; }
        public StatoSegmento Stato { get; set; }
        public string AltroTeam { get; set; }
    }

    public partial class PianificazioneService
    {
        // La regola degli stati di uno slot per un team, condivisa da Home, Pianificazione del capogruppo e scheda barca.
        // L'assegnazione propria prevale sul blocco e vale anche su una barca non gestita.
        internal static (StatoSegmento Stato, string AltroTeam) SegmentoDelTeam(Guid teamId, bool gestita,
            AssegnazioneTeam assegnazione, bool bloccato, bool iniziato)
        {
            if (assegnazione?.TeamId == teamId)
                return (assegnazione.Origine == OrigineAssegnazione.Supervisore ? StatoSegmento.Imposto : StatoSegmento.Scelto, null);
            if (!gestita)
                return (StatoSegmento.Vuoto, null);
            if (assegnazione != null)
                return (StatoSegmento.AltroTeam, assegnazione.Team.Nome);
            if (bloccato)
                return (StatoSegmento.NonLavorativo, null);
            return (iniziato ? StatoSegmento.Vuoto : StatoSegmento.DaScegliere, null);
        }

        // Il team gestisce la barca. Home e Pianificazione del capogruppo escludono un gestore archiviato
        // (conArchiviati: false). La scheda barca del supervisore lo conta (conArchiviati: true): deve
        // mostrare chi gestisce ancora la barca per poterla riassegnare.
        internal static bool Gestita(Barca barca, Guid teamId, bool conArchiviati) =>
            barca.Gestione?.TeamGestoreId == teamId
                && (conArchiviati || barca.Gestione.TeamGestore.DataArchiviazione == null);

        // Su un sito c'è al massimo una barca al giorno: la partenza di una precede l'arrivo della successiva.
        internal static Barca BarcaDelGiorno(IEnumerable<Barca> barche, DateOnly data) =>
            barche.SingleOrDefault(b => b.Arrivo <= data && data <= b.Partenza);

        public async Task<HomeCapogruppoDTO> Query(HomeCapogruppoQuery qry)
        {
            if (qry.Giorni < 1)
                throw new ArgumentOutOfRangeException(nameof(qry), "La griglia ha almeno un giorno.");

            var giorni = Enumerable.Range(0, qry.Giorni).Select(i => qry.Oggi.AddDays(i)).ToList();
            var ultimo = giorni[^1];

            var siti = await _dbContext.Siti.AsNoTracking().OrderBy(s => s.Ordine).ToListAsync();

            // Tutte le barche non ancora partite: il prossimo turno e quello che resta da scegliere vanno oltre la griglia.
            var barche = await _dbContext.Barche.AsNoTracking()
                .Where(b => b.Partenza >= qry.Oggi)
                .Include(b => b.Gestione).ThenInclude(g => g.TeamGestore)
                .Include(b => b.SlotNonLavorativi)
                .Include(b => b.AssegnazioniTeam).ThenInclude(x => x.Team)
                .OrderBy(b => b.Arrivo)
                .ToListAsync();

            bool GestitaDalTeam(Barca b) => Gestita(b, qry.TeamId, conArchiviati: false);

            bool Iniziato(DateOnly data, Slot slot) => RichiesteTempo.InizioSlot(data, slot) <= qry.Istante;

            SegmentoDTO Segmento(Barca barca, DateOnly data, Slot slot)
            {
                var assegnazione = barca?.AssegnazioniTeam.SingleOrDefault(x => x.Data == data && x.Slot == slot);

                var bloccato = barca?.SlotNonLavorativi.Any(x => x.Data == data && x.Slot == slot) == true;
                var (stato, altroTeam) = SegmentoDelTeam(qry.TeamId, barca != null && GestitaDalTeam(barca), assegnazione, bloccato, Iniziato(data, slot));
                return new SegmentoDTO { Slot = slot, Stato = stato, AltroTeam = altroTeam };
            }

            var nomiSiti = siti.ToDictionary(s => s.Id, s => s.Nome);

            var turni = barche
                .SelectMany(b => b.AssegnazioniTeam
                    .Where(x => x.TeamId == qry.TeamId)
                    .Select(x => (x.Data, x.Slot, Barca: b)))
                .GroupBy(x => (x.Data, x.Slot))
                .OrderBy(g => g.Key.Data).ThenBy(g => g.Key.Slot)
                .Select(g => new TurnoDelTeamDTO
                {
                    Data = g.Key.Data,
                    Slot = g.Key.Slot,
                    Dove = siti
                        .SelectMany(s => g.Where(x => x.Barca.SitoId == s.Id))
                        .Select(x => new PostoDTO
                        {
                            SitoId = x.Barca.SitoId,
                            Sito = nomiSiti[x.Barca.SitoId],
                            BarcaId = x.Barca.Id,
                            Barca = x.Barca.Nome
                        })
                        .ToList()
                })
                .ToList();

            var adesso = turni.SingleOrDefault(t =>
                Iniziato(t.Data, t.Slot) && qry.Istante < RichiesteTempo.FineSlot(t.Data, t.Slot));

            var daPianificare = barche
                .Where(GestitaDalTeam)
                .Select(b =>
                {
                    var primo = b.Arrivo > qry.Oggi ? b.Arrivo : qry.Oggi;
                    var daScegliere = Enumerable.Range(0, b.Partenza.DayNumber - primo.DayNumber + 1)
                        .SelectMany(i => Enum.GetValues<Slot>().Select(s => Segmento(b, primo.AddDays(i), s)))
                        .Count(s => s.Stato == StatoSegmento.DaScegliere);

                    return new DaPianificareDTO
                    {
                        BarcaId = b.Id,
                        Barca = b.Nome,
                        Sito = nomiSiti[b.SitoId],
                        Arrivo = b.Arrivo,
                        SlotDaScegliere = daScegliere
                    };
                })
                .Where(d => d.SlotDaScegliere > 0)
                .ToList();

            return new HomeCapogruppoDTO
            {
                Giorni = giorni,
                AdessoInTurno = adesso,
                ProssimoTurno = turni.FirstOrDefault(t => Iniziato(t.Data, t.Slot) == false),
                DaPianificare = daPianificare,
                Siti = siti.Select(sito =>
                {
                    var delSito = barche.Where(b => b.SitoId == sito.Id && b.Arrivo <= ultimo).ToList();

                    var giorniDelSito = giorni.Select(data =>
                    {
                        // Su un sito c'è al massimo una barca al giorno.
                        var barca = BarcaDelGiorno(delSito, data);

                        return new GiornoCapogruppoDTO
                        {
                            Data = data,
                            BarcaId = barca?.Id,
                            Segmenti = Enum.GetValues<Slot>().Select(s => Segmento(barca, data, s)).ToList()
                        };
                    }).ToList();

                    return new SitoCapogruppoDTO
                    {
                        Id = sito.Id,
                        Nome = sito.Nome,
                        TeamAlLavoroAdesso = adesso?.Dove.Any(d => d.SitoId == sito.Id) == true,
                        Attenuata = delSito.Any(GestitaDalTeam) == false && giorniDelSito
                            .SelectMany(g => g.Segmenti)
                            .All(s => s.Stato is not (StatoSegmento.Scelto or StatoSegmento.Imposto)),
                        Barche = delSito
                            .Select(b => new BarcaCapogruppoDTO
                            {
                                Id = b.Id,
                                Nome = b.Nome,
                                Arrivo = b.Arrivo,
                                Partenza = b.Partenza,
                                GestitaDalTeam = GestitaDalTeam(b)
                            })
                            .ToList(),
                        Giorni = giorniDelSito
                    };
                }).ToList()
            };
        }
    }
}
