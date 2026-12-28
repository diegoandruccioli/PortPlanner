using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Pianificazione
{
    public class VerificaGestoreBarcaQuery
    {
        public Guid BarcaId { get; set; }
        public Guid TeamId { get; set; }
        public Guid CapogruppoId { get; set; }
    }

    public class BarcaGestitaAlSitoQuery
    {
        public Guid SitoId { get; set; }
        public Guid TeamId { get; set; }
        public Guid CapogruppoId { get; set; }
        public DateOnly Oggi { get; set; }
    }

    public class GestioneBarcaQuery
    {
        public Guid BarcaId { get; set; }
        public DateTimeOffset Istante { get; set; }
        public Guid? TeamId { get; set; }
        public Guid? CapogruppoId { get; set; }
    }

    public class TeamGestoreDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Guid? CapogruppoId { get; set; }
        public string Capogruppo { get; set; }
        public int Membri { get; set; }
    }

    public class CellaBarcaDTO
    {
        public Slot Slot { get; set; }
        public bool Bloccata { get; set; }
        public bool Iniziata { get; set; }
        public Guid? TeamId { get; set; }
        public string Team { get; set; }
        public OrigineAssegnazione? Origine { get; set; }
        public StatoSegmento Stato { get; set; }
    }

    public class GiornoBarcaDTO
    {
        public DateOnly Data { get; set; }
        public CellaBarcaDTO[] Celle { get; set; }
    }

    public class GestioneBarcaDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public string Sito { get; set; }
        public DateOnly Arrivo { get; set; }
        public DateOnly Partenza { get; set; }
        public TeamGestoreDTO Gestore { get; set; }
        public IReadOnlyList<TeamGestoreDTO> TeamDisponibili { get; set; }
        public GiornoBarcaDTO[] Giorni { get; set; }
        public string Versione { get; set; }
        public int SlotLavorabili { get; set; }
        public int SlotNonLavorativi { get; set; }
        public int SlotScelti { get; set; }
        public int SlotDaScegliere { get; set; }
    }

    public partial class PianificazioneService
    {
        private static readonly Slot[] FasceBarca = Enum.GetValues<Slot>();

        public Task<bool> Query(VerificaGestoreBarcaQuery qry) =>
            GestioniDelCapogruppo(qry.TeamId, qry.CapogruppoId).AnyAsync(g => g.BarcaId == qry.BarcaId);

        public Task<Guid?> Query(BarcaGestitaAlSitoQuery qry) =>
            GestioniDelCapogruppo(qry.TeamId, qry.CapogruppoId)
                .Where(g => g.Barca.SitoId == qry.SitoId && g.Barca.Arrivo <= qry.Oggi && g.Barca.Partenza >= qry.Oggi)
                .Select(g => (Guid?)g.BarcaId).SingleOrDefaultAsync();

        private IQueryable<GestioneBarca> GestioniDelCapogruppo(Guid teamId, Guid capo) =>
            _dbContext.GestioniBarche.AsNoTracking().Where(g => g.TeamGestoreId == teamId &&
                g.TeamGestore.DataArchiviazione == null && g.TeamGestore.CapogruppoId == capo);

        public async Task<GestioneBarcaDTO> Query(GestioneBarcaQuery qry)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var stato = await CaricaStatoBarca(qry.BarcaId);
            if (stato == null || qry.TeamId.HasValue && !PuoPianificare(stato.Barca, qry.TeamId, qry.CapogruppoId))
                return null;

            var barca = stato.Barca;
            var gestore = barca.Gestione?.TeamGestore;
            var team = qry.TeamId.HasValue ? Array.Empty<TeamGestoreDTO>() :
                (await _dbContext.Team.AsNoTracking().Where(t => t.DataArchiviazione == null)
                    .OrderBy(t => t.Nome).Select(t => new
                    {
                        t.Id, t.Nome, t.CapogruppoId,
                        Capogruppo = t.Capogruppo == null ? null : t.Capogruppo.Utente,
                        Membri = t.Membri.Count
                    }).ToListAsync()).Select(t => new TeamGestoreDTO
                    {
                        Id = t.Id,
                        Nome = t.Nome,
                        CapogruppoId = t.CapogruppoId,
                        Capogruppo = t.Capogruppo?.NomeCompleto,
                        Membri = t.Membri
                    }).ToArray();
            var membri = gestore == null ? 0 : await _dbContext.Dipendenti.CountAsync(d => d.TeamId == gestore.Id);
            var scheda = gestore == null ? null :
                new TeamGestoreDTO
                {
                    Id = gestore.Id,
                    Nome = gestore.Nome,
                    CapogruppoId = gestore.CapogruppoId,
                    Capogruppo = gestore.Capogruppo?.Utente.NomeCompleto,
                    Membri = membri
                };

            // La scheda mostra anche un gestore archiviato: conArchiviati: true.
            var idGestore = gestore?.Id ?? Guid.Empty;
            var gestita = Gestita(barca, idGestore, conArchiviati: true);
            var turni = barca.AssegnazioniTeam.ToDictionary(t => (t.Data, t.Slot));
            var blocchi = barca.SlotNonLavorativi.Select(b => (b.Data, b.Slot)).ToHashSet();
            var giorni = Enumerable.Range(0, barca.Partenza.DayNumber - barca.Arrivo.DayNumber + 1)
                .Select(barca.Arrivo.AddDays).Select(data => new GiornoBarcaDTO
                {
                    Data = data,
                    Celle = FasceBarca.Select(slot =>
                    {
                        var turno = turni.GetValueOrDefault((data, slot));
                        var bloccato = blocchi.Contains((data, slot));
                        var iniziato = RichiesteTempo.InizioSlot(data, slot) <= qry.Istante;
                        var (statoSlot, _) = SegmentoDelTeam(idGestore, gestita, turno, bloccato, iniziato);
                        return new CellaBarcaDTO
                        {
                            Slot = slot,
                            Bloccata = bloccato,
                            Iniziata = iniziato,
                            TeamId = turno?.TeamId,
                            Team = turno?.Team.Nome,
                            Origine = turno?.Origine,
                            Stato = statoSlot
                        };
                    }).ToArray()
                }).ToArray();

            var celle = giorni.SelectMany(g => g.Celle).ToList();
            return new GestioneBarcaDTO
            {
                Id = barca.Id,
                Nome = barca.Nome,
                Sito = barca.Sito.Nome,
                Arrivo = barca.Arrivo,
                Partenza = barca.Partenza,
                Gestore = scheda,
                TeamDisponibili = team,
                Giorni = giorni,
                Versione = VersioneBarca(stato),
                SlotLavorabili = celle.Count(c => !c.Bloccata || c.Origine == OrigineAssegnazione.Supervisore),
                SlotNonLavorativi = celle.Count(c => c.Bloccata && c.Origine != OrigineAssegnazione.Supervisore),
                SlotScelti = celle.Count(c => c.Stato == StatoSegmento.Scelto),
                SlotDaScegliere = celle.Count(c => c.Stato == StatoSegmento.DaScegliere)
            };
        }

        private sealed class StatoBarca
        {
            public Barca Barca { get; set; }
            public Richiesta[] Richieste { get; set; }
        }

        private async Task<StatoBarca> CaricaStatoBarca(Guid id, bool traccia = false)
        {
            var barche = traccia ? _dbContext.Barche.AsTracking() : _dbContext.Barche.AsNoTracking();
            var barca = await barche
                .Include(b => b.Sito)
                .Include(b => b.Gestione).ThenInclude(g => g.TeamGestore).ThenInclude(t => t.Capogruppo).ThenInclude(d => d.Utente)
                .Include(b => b.SlotNonLavorativi)
                .Include(b => b.AssegnazioniTeam).ThenInclude(t => t.Persone)
                .Include(b => b.AssegnazioniTeam).ThenInclude(t => t.Team)
                .SingleOrDefaultAsync(b => b.Id == id);
            if (barca == null)
                return null;

            var richieste = await _dbContext.Richieste.AsNoTracking()
                .Where(r => r.BarcaId == id && r.TeamRichiedenteId != null)
                .OrderBy(r => r.Id).ToArrayAsync();
            return new StatoBarca { Barca = barca, Richieste = richieste };
        }

        private string VersioneBarca(StatoBarca stato)
        {
            var b = stato.Barca;
            var impronta = new
            {
                b.Id, b.SitoId, b.Arrivo, b.Partenza,
                Gestore = b.Gestione?.TeamGestoreId,
                Capogruppo = b.Gestione?.TeamGestore?.CapogruppoId,
                Archiviato = b.Gestione?.TeamGestore?.DataArchiviazione,
                Gestione = TeamMutationGate.Shared.VersioneGestioneBarca(b.Id),
                Slot = Enumerable.Range(0, b.Partenza.DayNumber - b.Arrivo.DayNumber + 1)
                    .SelectMany(i => FasceBarca.Select(s => TeamMutationGate.Shared.VersioneSlot(b.Id, b.Arrivo.AddDays(i), s))),
                Blocchi = b.SlotNonLavorativi.OrderBy(x => x.Data).ThenBy(x => x.Slot).Select(x => new { x.Data, x.Slot }),
                Turni = b.AssegnazioniTeam.OrderBy(x => x.Data).ThenBy(x => x.Slot).Select(x => new
                {
                    x.Id, x.Data, x.Slot, x.TeamId, x.Origine,
                    Persone = x.Persone.OrderBy(p => p.Id).Select(p => new { p.Id, p.DipendenteId, p.Ruolo, p.NonSvolto })
                }),
                Richieste = stato.Richieste.Select(r => new
                {
                    r.Id, r.Stato, r.TeamRichiedenteId, r.AssegnazionePersonaId, r.DipendenteId, r.RichiedenteId, r.DestinatarioId
                })
            };
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(impronta)));
        }

        private static bool PuoPianificare(Barca barca, Guid? teamId, Guid? capogruppoId) =>
            teamId.HasValue && capogruppoId.HasValue && barca.Gestione?.TeamGestore is { DataArchiviazione: null } team
                && team.Id == teamId && team.CapogruppoId == capogruppoId;
    }
}
