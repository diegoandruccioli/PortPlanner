using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Avvisi;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Richieste
{
    public class CreaRichiestaCommand
    {
        public Guid DipendenteId { get; set; }
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Ruolo Ruolo { get; set; }
        public Guid TeamRichiedenteId { get; set; }
        public Guid RichiedenteId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class AccettaRichiestaCommand
    {
        public Guid RichiestaId { get; set; }
        public Guid DecisoreId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class RifiutaRichiestaCommand
    {
        public Guid RichiestaId { get; set; }
        public Guid DecisoreId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class RitiraRichiestaCommand
    {
        public Guid RichiestaId { get; set; }
        public Guid RichiedenteId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class AnnullaAccettazioneCommand
    {
        public Guid RichiestaId { get; set; }
        public Guid? DecisioneId { get; set; }
        public Guid DecisoreId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class AnnullaRifiutoCommand
    {
        public Guid RichiestaId { get; set; }
        public Guid? DecisioneId { get; set; }
        public Guid DecisoreId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class ScadiRichiesteCommand
    {
        public DateTimeOffset Istante { get; set; }
    }

    public class AnnullaRichiesteSlotCommand
    {
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Guid TeamRichiedenteId { get; set; }
        public Guid? DipendenteId { get; set; }
    }

    public class RipristinaRichiesteSlotCommand
    {
        public List<Guid> RichiestaIds { get; set; } = new();
        public DateTimeOffset Istante { get; set; }
    }

    public partial class RichiesteService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly TeamMutationGate _mutationGate;
        private readonly ValidazioneService _validazione;

        public RichiesteService(PortPlannerDbContext dbContext, TeamMutationGate mutationGate = null,
            ValidazioneService validazione = null)
        {
            _dbContext = dbContext;
            _mutationGate = mutationGate ?? TeamMutationGate.Shared;
            _validazione = validazione ?? new ValidazioneService(dbContext);
        }

        public async Task<RichiestaDTO> Handle(CreaRichiestaCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // Una richiesta non può nascere dopo l'inizio dello slot, perché non sarebbe più decidibile.
            if (RichiesteTempo.InizioSlot(cmd.Data, cmd.Slot) <= cmd.Istante)
                throw new InvalidOperationException("Non è possibile creare una richiesta per uno slot già iniziato.");

            var persona = await _dbContext.Dipendenti
                .Include(d => d.Team).ThenInclude(t => t.Capogruppo).ThenInclude(c => c.Utente)
                .Include(d => d.Ruoli)
                .SingleAsync(d => d.Id == cmd.DipendenteId);
            var teamRichiedente = await _dbContext.Team
                .Include(t => t.Capogruppo).ThenInclude(c => c.Utente)
                .SingleOrDefaultAsync(t => t.Id == cmd.TeamRichiedenteId && t.DataArchiviazione == null);
            if (teamRichiedente == null)
                throw new InvalidOperationException("Il team richiedente non esiste o è stato archiviato.");
            var richiedente = await _dbContext.Utenti
                .Include(u => u.Dipendente).ThenInclude(d => d.Team)
                .SingleAsync(u => u.Id == cmd.RichiedenteId);
            var barca = await _dbContext.Barche.SingleAsync(b => b.Id == cmd.BarcaId);

            if (richiedente.IsSupervisore == false
                && (richiedente.Dipendente == null
                    || richiedente.Dipendente.TeamId != teamRichiedente.Id
                    || teamRichiedente.CapogruppoId != richiedente.Dipendente.Id))
                throw new InvalidOperationException("Solo il capogruppo del team o il supervisore può creare la richiesta.");

            if (persona.TeamId == teamRichiedente.Id)
                throw new InvalidOperationException("Una persona del team richiedente non va richiesta da un altro team.");

            if (cmd.Data < barca.Arrivo || cmd.Data > barca.Partenza)
                throw new InvalidOperationException("La data richiesta non rientra nel periodo della barca.");

            var puoFareIlRuolo = persona.PuoFare(cmd.Ruolo);
            if (puoFareIlRuolo == false)
                throw new InvalidOperationException("La persona non è abilitata al ruolo richiesto.");

            var assegnazione = await _dbContext.AssegnazioniTeam
                .SingleOrDefaultAsync(a => a.BarcaId == cmd.BarcaId
                    && a.Data == cmd.Data
                    && a.Slot == cmd.Slot
                    && a.TeamId == cmd.TeamRichiedenteId);
            if (assegnazione == null)
                throw new InvalidOperationException("Il team richiedente non è assegnato allo slot richiesto.");

            var giaAssegnata = await _dbContext.AssegnazioniPersone.AnyAsync(p =>
                p.DipendenteId == cmd.DipendenteId
                && p.NonSvolto == false
                && p.AssegnazioneTeam.Data == cmd.Data
                && p.AssegnazioneTeam.Slot == cmd.Slot);
            if (giaAssegnata)
                throw new InvalidOperationException("La persona è già assegnata a un team nello slot richiesto.");

            var destinatario = persona.Team == null || persona.Team.DataArchiviazione != null
                ? await _dbContext.Utenti.SingleAsync(u => u.IsSupervisore)
                : persona.Team.Capogruppo.Utente;

            var richiesteConcorrenti = await _dbContext.Richieste
                .Where(r => r.DipendenteId == cmd.DipendenteId
                    && r.Data == cmd.Data
                    && r.Slot == cmd.Slot
                    && r.Stato == StatoRichiesta.InAttesa)
                .Select(r => new { r.TeamRichiedenteId, r.Data, r.Slot })
                .ToListAsync();

            var richiesteEffettive = richiesteConcorrenti
                .Where(r => RichiesteTempo.InizioSlot(r.Data, r.Slot) > cmd.Istante)
                .ToList();
            if (richiesteEffettive.Any(r => r.TeamRichiedenteId == cmd.TeamRichiedenteId))
                throw new InvalidOperationException("Esiste già una richiesta in attesa dello stesso team per la persona e lo slot richiesti.");

            var avvisi = richiesteEffettive
                .Where(r => r.TeamRichiedenteId != cmd.TeamRichiedenteId)
                .Select(_ => "Esiste già una richiesta in attesa per la stessa persona e lo stesso slot da un altro team.")
                .Distinct()
                .ToList();

            var richiesta = new Richiesta
            {
                Dipendente = persona,
                Barca = barca,
                Data = cmd.Data,
                Slot = cmd.Slot,
                Ruolo = cmd.Ruolo,
                TeamRichiedente = teamRichiedente,
                TeamRichiedenteIdStorico = teamRichiedente.Id,
                TeamRichiedenteNomeStorico = teamRichiedente.Nome,
                Richiedente = richiedente,
                Destinatario = destinatario,
                Stato = StatoRichiesta.InAttesa
            };

            _dbContext.Richieste.Add(richiesta);
            await _dbContext.SaveChangesAsync();

            return InDTO(richiesta, avvisi);
        }

        public async Task<RichiestaDTO> Handle(AccettaRichiestaCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // L'accettazione registra la decisione e crea l'assegnazione puntuale nello slot del richiedente.
            var richiesta = await CaricaDecisione(cmd.RichiestaId);
            VerificaStato(richiesta, StatoRichiesta.InAttesa);
            VerificaSlotFuturo(richiesta, cmd.Istante);
            await VerificaTeamAttivo(richiesta.TeamRichiedenteId);
            var decisore = await VerificaDecisore(richiesta, cmd.DecisoreId);
            VerificaDestinatario(richiesta);
            var assegnazione = await TurnoRichiedente(richiesta);

            var giaAssegnata = await _dbContext.AssegnazioniPersone.AnyAsync(p =>
                p.DipendenteId == richiesta.DipendenteId
                && p.NonSvolto == false
                && p.AssegnazioneTeam.Data == richiesta.Data
                && p.AssegnazioneTeam.Slot == richiesta.Slot);
            if (giaAssegnata)
                throw new InvalidOperationException("La persona è già assegnata a un team nello slot richiesto.");

            var valutazione = await _validazione.Query(new ValutaTurnoQuery
            {
                DipendenteId = richiesta.DipendenteId.Value,
                Data = richiesta.Data,
                Slot = richiesta.Slot,
                Istante = cmd.Istante
            });
            if (valutazione.AvvisiForti.Count > 0)
                throw new InvalidOperationException("Il lavoratore non è più disponibile per il turno richiesto. La richiesta resta in attesa.");

            var avvisi = PreparaAvvisiAccettazione(richiesta, decisore, cmd.Istante, valutazione.Avvisi.Select(a => a.Testo).ToList());
            var assegnazionePersona = new AssegnazionePersona
            {
                AssegnazioneTeam = assegnazione,
                AssegnatoIl = cmd.Istante,
                DipendenteId = richiesta.DipendenteId.GetValueOrDefault(),
                Ruolo = richiesta.Ruolo
            };
            _dbContext.AssegnazioniPersone.Add(assegnazionePersona);
            richiesta.ConservaAssegnazioneStorica(assegnazionePersona.Id, assegnazionePersona.DipendenteId);
            richiesta.AssegnazionePersona = assegnazionePersona;
            Decidi(richiesta, StatoRichiesta.Accettata, cmd.DecisoreId, cmd.Istante);
            RegistraAvvisiDecisione(richiesta, avvisi);

            var notifica = NotificheService.PreparaNuovoTurno(assegnazionePersona.DipendenteId, richiesta.BarcaId,
                richiesta.Data, richiesta.Slot, richiesta.Barca.Nome, richiesta.Barca.Sito.Nome, cmd.Istante,
                NotificheService.AltroTeam(richiesta.Dipendente.TeamId, richiesta.TeamRichiedente));
            notifica.DecisioneRichiestaId = richiesta.DecisioneId;
            _dbContext.Notifiche.Add(notifica);

            await _mutationGate.SalvaSlot(_dbContext,
                new ChiaveSlot(assegnazione.BarcaId, assegnazione.Data, assegnazione.Slot));
            var esito = InDTO(richiesta);
            esito.NotifichePerDipendente = NotificheService.RegistraNotifiche(new[] { notifica }, out _);
            return esito;
        }

        public async Task<RichiestaDTO> Handle(RifiutaRichiestaCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // Il rifiuto conserva l'esito e chi lo ha deciso senza creare un'assegnazione.
            var richiesta = await CaricaDecisione(cmd.RichiestaId);
            VerificaStato(richiesta, StatoRichiesta.InAttesa);
            VerificaSlotFuturo(richiesta, cmd.Istante);
            await VerificaTeamAttivo(richiesta.TeamRichiedenteId);
            var decisore = await VerificaDecisore(richiesta, cmd.DecisoreId);
            VerificaDestinatario(richiesta);
            await TurnoRichiedente(richiesta);

            var avviso = PreparaEsito(richiesta, "rifiutata", decisore.NomeCompleto, cmd.Istante);
            Decidi(richiesta, StatoRichiesta.Rifiutata, cmd.DecisoreId, cmd.Istante);
            if (avviso != null)
                RegistraAvvisiDecisione(richiesta, new[] { avviso });
            await _dbContext.SaveChangesAsync();
            return InDTO(richiesta);
        }

        public async Task<RichiestaDTO> Handle(RitiraRichiestaCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // Solo chi ha inviato la richiesta può ritirarla prima dell'inizio dello slot.
            var richiesta = await _dbContext.Richieste.SingleAsync(r => r.Id == cmd.RichiestaId);
            VerificaStato(richiesta, StatoRichiesta.InAttesa);
            VerificaSlotFuturo(richiesta, cmd.Istante);
            await VerificaTeamAttivo(richiesta.TeamRichiedenteId);
            if (richiesta.RichiedenteId != cmd.RichiedenteId)
                throw new InvalidOperationException("Solo il richiedente può ritirare la richiesta.");

            richiesta.Stato = StatoRichiesta.Ritirata;
            await _dbContext.SaveChangesAsync();
            return InDTO(richiesta);
        }

        public async Task<RichiestaDTO> Handle(AnnullaAccettazioneCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // L'accettazione si annulla solo se l'assegnazione creata è ancora quella originale e lo slot è futuro.
            var richiesta = await CaricaDecisione(cmd.RichiestaId);
            VerificaStato(richiesta, StatoRichiesta.Accettata);
            VerificaDecisioneCorrente(richiesta, cmd.DecisioneId);
            VerificaSlotFuturo(richiesta, cmd.Istante);
            await VerificaTeamAttivo(richiesta.TeamRichiedenteId);
            VerificaDestinatario(richiesta);
            await VerificaAutorizzazioneAnnullamento(richiesta, cmd.DecisoreId);

            var assegnazionePersona = richiesta.AssegnazionePersonaId == null
                ? null
                : await _dbContext.AssegnazioniPersone
                    .Include(p => p.AssegnazioneTeam)
                    .SingleOrDefaultAsync(p => p.Id == richiesta.AssegnazionePersonaId);
            if (assegnazionePersona == null)
                throw new InvalidOperationException("L'assegnazione creata dalla richiesta non esiste più.");

            var assegnazione = assegnazionePersona.AssegnazioneTeam;
            var assegnazioneCorretta = assegnazionePersona.DipendenteId == richiesta.DipendenteId
                && assegnazionePersona.Ruolo == richiesta.Ruolo && !assegnazionePersona.NonSvolto
                && assegnazione.BarcaId == richiesta.BarcaId
                && assegnazione.Data == richiesta.Data
                && assegnazione.Slot == richiesta.Slot
                && richiesta.TeamRichiedenteId.HasValue
                && assegnazione.TeamId == richiesta.TeamRichiedenteId.Value;
            if (assegnazioneCorretta == false)
                throw new InvalidOperationException("La persona è stata spostata dopo l'accettazione.");

            var dipendenteId = assegnazionePersona.DipendenteId;
            var ids = await _dbContext.Notifiche
                .Where(n => n.DipendenteId == dipendenteId && richiesta.DecisioneId != null
                    && n.DecisioneRichiestaId == richiesta.DecisioneId)
                .Select(n => n.Id).ToListAsync();
            var notifiche = await NotificheService.PreparaAnnullamentoTurni(_dbContext, ids,
                new List<Guid> { dipendenteId }, richiesta.Data, richiesta.Slot, richiesta.Barca.Nome,
                richiesta.Barca.Sito.Nome, cmd.Istante);
            // Le accettazioni storiche possono non avere una notifica di ingresso da annullare.
            if (ids.Count == 0)
            {
                var rimozione = NotificheService.PreparaTurnoRimosso(dipendenteId, richiesta.Data, richiesta.Slot,
                    richiesta.Barca.Nome, richiesta.Barca.Sito.Nome, cmd.Istante);
                _dbContext.Notifiche.Add(rimozione);
                notifiche.Add(rimozione);
            }

            await _dbContext.ScollegaRichiesteDaAssegnazioni(new[] { assegnazionePersona });
            _dbContext.AssegnazioniPersone.Remove(assegnazionePersona);
            richiesta.AssegnazionePersona = null;
            richiesta.AssegnazionePersonaId = null;
            await TogliAvvisiDecisione(richiesta);
            AnnullaDecisione(richiesta);
            await _mutationGate.SalvaSlot(_dbContext,
                new ChiaveSlot(assegnazione.BarcaId, assegnazione.Data, assegnazione.Slot));
            var esito = InDTO(richiesta);
            esito.NotifichePerDipendente = NotificheService.RegistraNotifiche(notifiche, out _);
            return esito;
        }

        public async Task<RichiestaDTO> Handle(AnnullaRifiutoCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // L'annullamento del rifiuto riapre la richiesta senza alterare l'identità di chi l'aveva inviata.
            var richiesta = await CaricaDecisione(cmd.RichiestaId);
            VerificaStato(richiesta, StatoRichiesta.Rifiutata);
            VerificaDecisioneCorrente(richiesta, cmd.DecisioneId);
            VerificaSlotFuturo(richiesta, cmd.Istante);
            await VerificaTeamAttivo(richiesta.TeamRichiedenteId);
            VerificaDestinatario(richiesta);
            await VerificaAutorizzazioneAnnullamento(richiesta, cmd.DecisoreId);
            await TurnoRichiedente(richiesta);

            var richiestaUgualeInAttesa = await _dbContext.Richieste.AnyAsync(r =>
                r.Id != richiesta.Id
                && r.DipendenteId == richiesta.DipendenteId
                && r.Data == richiesta.Data
                && r.Slot == richiesta.Slot
                && r.TeamRichiedenteId == richiesta.TeamRichiedenteId
                && r.Stato == StatoRichiesta.InAttesa);
            if (richiestaUgualeInAttesa)
                throw new InvalidOperationException("Esiste già una richiesta in attesa per la stessa persona, data, slot e team.");

            await TogliAvvisiDecisione(richiesta);
            AnnullaDecisione(richiesta);
            await _dbContext.SaveChangesAsync();
            return InDTO(richiesta);
        }

        private static void VerificaPartecipantiPresenti(Richiesta richiesta)
        {
            if (!richiesta.DipendenteId.HasValue || !richiesta.RichiedenteId.HasValue || !richiesta.DestinatarioId.HasValue)
                throw new InvalidOperationException("La richiesta non è riapribile perché un partecipante è stato eliminato.");
        }

        public Task<List<Guid>> Handle(AnnullaRichiesteSlotCommand cmd) => AnnullaPerSlot(cmd, salva: true);

        internal async Task<List<Guid>> AnnullaPerSlot(AnnullaRichiesteSlotCommand cmd, bool salva)
        {
            var richieste = await _dbContext.Richieste
                .Where(r => r.BarcaId == cmd.BarcaId
                    && r.Data == cmd.Data
                    && r.Slot == cmd.Slot
                    && r.TeamRichiedenteId == cmd.TeamRichiedenteId
                    && (cmd.DipendenteId == null || r.DipendenteId == cmd.DipendenteId.Value)
                    && (r.Stato == StatoRichiesta.InAttesa
                        || r.Stato == StatoRichiesta.Accettata && r.AssegnazionePersonaId != null))
                .ToListAsync();

            var assegnazioneIds = richieste.Where(r => r.AssegnazionePersonaId.HasValue)
                .Select(r => r.AssegnazionePersonaId.Value).ToList();
            var lavoratori = await _dbContext.AssegnazioniPersone.AsNoTracking()
                .Where(a => assegnazioneIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.DipendenteId);
            var toccate = new List<Guid>();
            foreach (var richiesta in richieste)
            {
                if (richiesta.Stato == StatoRichiesta.InAttesa)
                {
                    richiesta.Stato = StatoRichiesta.Annullata;
                    toccate.Add(richiesta.Id);
                }
                else
                {
                    var dipendenteId = lavoratori.TryGetValue(richiesta.AssegnazionePersonaId.Value, out var lavoratore)
                        ? (Guid?)lavoratore : null;
                    richiesta.ScollegaAssegnazione(dipendenteId);
                    toccate.Add(richiesta.Id);
                }
            }

            if (salva && toccate.Count > 0)
                await _dbContext.SaveChangesAsync();

            return toccate;
        }

        public Task<List<Guid>> Handle(RipristinaRichiesteSlotCommand cmd) => RipristinaPerSlot(cmd, null);

        // Se arriva un turno appena ricreato, collegamenti e stati saranno salvati con il turno.
        internal async Task<List<Guid>> RipristinaPerSlot(RipristinaRichiesteSlotCommand cmd, AssegnazioneTeam turnoDaSalvare)
        {
            var ids = cmd.RichiestaIds.Distinct().ToList();
            if (ids.Count == 0)
                return new List<Guid>();

            var richieste = await _dbContext.Richieste
                .Where(r => ids.Contains(r.Id))
                .ToListAsync();
            if (richieste.Count != ids.Count)
                throw new InvalidOperationException("Una o più richieste da ripristinare non esistono.");

            var teamIds = richieste.Select(r => r.TeamRichiedenteId).OfType<Guid>().Distinct().ToList();
            var teamEsistenti = new HashSet<Guid>(await _dbContext.Team.AsNoTracking()
                .Where(t => teamIds.Contains(t.Id) && t.DataArchiviazione == null).Select(t => t.Id).ToListAsync());
            var toccate = new List<Guid>();
            foreach (var richiesta in richieste)
            {
                if (richiesta.TeamRichiedenteId is not Guid teamId || !teamEsistenti.Contains(teamId))
                    continue;

                if (richiesta.Stato == StatoRichiesta.Annullata
                    && richiesta.DipendenteId.HasValue && richiesta.RichiedenteId.HasValue && richiesta.DestinatarioId.HasValue
                    && RichiesteTempo.InizioSlot(richiesta.Data, richiesta.Slot) > cmd.Istante)
                {
                    // Se nel frattempo ne è nata una uguale, questa resta annullata: non devono essercene due.
                    var doppione = await _dbContext.Richieste.AnyAsync(r =>
                        r.Id != richiesta.Id
                        && r.DipendenteId == richiesta.DipendenteId
                        && r.Data == richiesta.Data
                        && r.Slot == richiesta.Slot
                        && r.TeamRichiedenteId == richiesta.TeamRichiedenteId
                        && r.Stato == StatoRichiesta.InAttesa);
                    if (doppione)
                        continue;

                    richiesta.Stato = StatoRichiesta.InAttesa;
                    toccate.Add(richiesta.Id);
                    continue;
                }

                if (richiesta.Stato != StatoRichiesta.Accettata || richiesta.AssegnazionePersonaId != null)
                    continue;

                var assegnazionePersona = turnoDaSalvare != null
                    ? turnoDaSalvare.Persone.SingleOrDefault(p => p.DipendenteId == richiesta.DipendenteId)
                    : await _dbContext.AssegnazioniPersone.SingleOrDefaultAsync(p =>
                        p.DipendenteId == richiesta.DipendenteId
                        && p.AssegnazioneTeam.BarcaId == richiesta.BarcaId
                        && p.AssegnazioneTeam.Data == richiesta.Data
                        && p.AssegnazioneTeam.Slot == richiesta.Slot
                        && p.AssegnazioneTeam.TeamId == richiesta.TeamRichiedenteId);
                if (assegnazionePersona == null)
                    continue;

                var giaCollegata = turnoDaSalvare != null
                    ? richieste.Any(r => r.Id != richiesta.Id && r.AssegnazionePersonaId == assegnazionePersona.Id)
                    : await _dbContext.Richieste.AnyAsync(r =>
                        r.Id != richiesta.Id && r.AssegnazionePersonaId == assegnazionePersona.Id);
                if (giaCollegata)
                    throw new InvalidOperationException("L'assegnazione della persona è già collegata a un'altra richiesta.");

                richiesta.AssegnazionePersona = assegnazionePersona;
                richiesta.AssegnazionePersonaId = assegnazionePersona.Id;
                richiesta.ConservaAssegnazioneStorica(assegnazionePersona.Id, assegnazionePersona.DipendenteId);
                toccate.Add(richiesta.Id);
            }

            if (turnoDaSalvare == null && toccate.Count > 0)
                await _dbContext.SaveChangesAsync();

            return toccate;
        }

        public async Task<ScadiRichiesteDTO> Handle(ScadiRichiesteCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // La scadenza è esplicita e automatica: non registra un decisore né una decisione.
            var oggi = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(cmd.Istante, RichiesteTempo.FusoOrario).DateTime);
            var inAttesa = await ConPartecipanti(_dbContext.Richieste
                .Where(r => r.Stato == StatoRichiesta.InAttesa && r.Data <= oggi)).ToListAsync();
            var scadute = inAttesa.Where(r => RichiesteTempo.DeveScadere(r, cmd.Istante)).ToList();
            var avvisi = scadute.Select(r => PreparaEsito(r, "scaduta", "PortPlanner", RichiesteTempo.InizioSlot(r.Data, r.Slot)))
                .OfType<Avviso>().ToList();

            foreach (var richiesta in scadute)
                richiesta.Stato = StatoRichiesta.Scaduta;

            if (scadute.Count > 0)
            {
                _dbContext.Avvisi.AddRange(avvisi);
                await _dbContext.SaveChangesAsync();
            }

            return new ScadiRichiesteDTO
            {
                Richieste = scadute.Select(r => new RichiestaScadutaDTO
                {
                    Id = r.Id,
                    RichiedenteId = r.RichiedenteId.GetValueOrDefault(),
                    DestinatarioId = r.DestinatarioId.GetValueOrDefault(),
                    Data = r.Data,
                    Slot = r.Slot
                }).ToList()
            };
        }

        private async Task<Utente> VerificaDecisore(Richiesta richiesta, Guid decisoreId)
        {
            // Il supervisore può decidere ogni richiesta, mentre il capogruppo solo quelle a lui destinate.
            var decisore = await _dbContext.Utenti
                .Include(u => u.Dipendente).ThenInclude(d => d.Team)
                .SingleOrDefaultAsync(u => u.Id == decisoreId)
                ?? throw new InvalidOperationException("Il decisore non esiste più.");

            if (decisore.IsSupervisore)
                return decisore;

            if (decisore.Dipendente == null
                || decisore.Dipendente.Team == null
                || decisore.Dipendente.Team.DataArchiviazione != null
                || decisore.Dipendente.Team.CapogruppoId != decisore.Dipendente.Id
                || richiesta.DestinatarioId != decisore.Id)
                throw new InvalidOperationException("Solo il destinatario o il supervisore può decidere la richiesta.");
            return decisore;
        }

        private async Task VerificaTeamAttivo(Guid? teamId)
        {
            if (!teamId.HasValue
                || !await _dbContext.Team.AnyAsync(t => t.Id == teamId.Value && t.DataArchiviazione == null))
                throw new InvalidOperationException("Il team richiedente non esiste più.");
        }

        private async Task VerificaAutorizzazioneAnnullamento(Richiesta richiesta, Guid decisoreId)
        {
            var decisore = await _dbContext.Utenti.SingleAsync(u => u.Id == decisoreId);
            if (decisore.IsSupervisore == false && richiesta.DecisoreId != decisoreId)
                throw new InvalidOperationException("Solo chi ha preso la decisione o un supervisore può annullarla.");
            await VerificaDecisore(richiesta, decisoreId);
        }

        private static void VerificaStato(Richiesta richiesta, StatoRichiesta statoAtteso)
        {
            if (richiesta.Stato != statoAtteso)
                throw new InvalidOperationException($"La richiesta deve essere nello stato {statoAtteso} per questa operazione.");
        }

        private static void VerificaSlotFuturo(Richiesta richiesta, DateTimeOffset istante)
        {
            // L'uguaglianza all'inizio dello slot lo rende già iniziato e non più modificabile.
            if (RichiesteTempo.InizioSlot(richiesta.Data, richiesta.Slot) <= istante)
                throw new InvalidOperationException("Lo slot richiesto è già iniziato.");
        }

        private static void Decidi(Richiesta richiesta, StatoRichiesta stato, Guid decisoreId, DateTimeOffset istante)
        {
            richiesta.Stato = stato;
            richiesta.DecisoreId = decisoreId;
            richiesta.DecisaIl = istante;
            richiesta.DecisioneId = Guid.NewGuid();
        }

        private static void AnnullaDecisione(Richiesta richiesta)
        {
            // La richiesta torna pendente solo dopo aver cancellato i dati della decisione annullata.
            richiesta.Stato = StatoRichiesta.InAttesa;
            richiesta.DecisoreId = null;
            richiesta.Decisore = null;
            richiesta.DecisaIl = null;
            richiesta.DecisioneId = null;
        }

        private static RichiestaDTO InDTO(Richiesta richiesta, System.Collections.Generic.List<string> avvisi = null) =>
            new()
            {
                Id = richiesta.Id,
                DipendenteId = richiesta.DipendenteId.GetValueOrDefault(),
                BarcaId = richiesta.BarcaId,
                Data = richiesta.Data,
                Slot = richiesta.Slot,
                Ruolo = richiesta.Ruolo,
                TeamRichiedenteId = richiesta.TeamRichiedenteId,
                TeamRichiedenteIdStorico = richiesta.TeamRichiedenteIdStorico,
                TeamRichiedenteNomeStorico = richiesta.TeamRichiedenteNomeStorico,
                RichiedenteId = richiesta.RichiedenteId.GetValueOrDefault(),
                DestinatarioId = richiesta.DestinatarioId.GetValueOrDefault(),
                Stato = richiesta.Stato,
                DecisoreId = richiesta.DecisoreId,
                DecisaIl = richiesta.DecisaIl,
                DecisioneId = richiesta.DecisioneId,
                AssegnazionePersonaId = richiesta.AssegnazionePersonaId,
                AssegnazionePersonaIdStorico = richiesta.AssegnazionePersonaIdStorico,
                AssegnazioneDipendenteIdStorico = richiesta.AssegnazioneDipendenteIdStorico,
                Avvisi = avvisi ?? new System.Collections.Generic.List<string>()
            };
    }
}
