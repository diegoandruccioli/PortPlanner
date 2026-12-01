using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.GestioneTeam;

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
        public DateTimeOffset Istante { get; set; }
    }

    public class AnnullaRifiutoCommand
    {
        public Guid RichiestaId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class ScadiRichiesteCommand
    {
        public DateTimeOffset Istante { get; set; }
    }

    public partial class RichiesteService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly TeamMutationGate _mutationGate;

        public RichiesteService(PortPlannerDbContext dbContext, TeamMutationGate mutationGate = null)
        {
            _dbContext = dbContext;
            _mutationGate = mutationGate ?? TeamMutationGate.Shared;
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
                .SingleAsync(t => t.Id == cmd.TeamRichiedenteId);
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

            var puoFareIlRuolo = cmd.Ruolo == Ruolo.Operaio
                || persona.RuoloPrincipale == cmd.Ruolo
                || persona.Ruoli.Any(r => r.Ruolo == cmd.Ruolo);
            if (puoFareIlRuolo == false)
                throw new InvalidOperationException("La persona non è abilitata al ruolo richiesto.");

            var assegnazione = await _dbContext.AssegnazioniTeam
                .SingleOrDefaultAsync(a => a.BarcaId == cmd.BarcaId
                    && a.Data == cmd.Data
                    && a.Slot == cmd.Slot
                    && a.TeamId == cmd.TeamRichiedenteId);
            if (assegnazione == null)
                throw new InvalidOperationException("Il team richiedente non è assegnato allo slot richiesto.");

            var destinatario = persona.Team == null
                ? await _dbContext.Utenti.SingleAsync(u => u.IsSupervisore)
                : persona.Team.Capogruppo.Utente;

            var richiesteConcorrenti = await _dbContext.Richieste
                .Where(r => r.DipendenteId == cmd.DipendenteId
                    && r.Data == cmd.Data
                    && r.Slot == cmd.Slot
                    && r.TeamRichiedenteId != cmd.TeamRichiedenteId
                    && r.Stato == StatoRichiesta.InAttesa)
                .Select(r => new { r.Data, r.Slot })
                .ToListAsync();

            var avvisi = richiesteConcorrenti
                .Where(r => RichiesteTempo.InizioSlot(r.Data, r.Slot) > cmd.Istante)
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
            var richiesta = await _dbContext.Richieste.SingleAsync(r => r.Id == cmd.RichiestaId);
            VerificaStato(richiesta, StatoRichiesta.InAttesa);
            VerificaSlotFuturo(richiesta, cmd.Istante);
            if (!richiesta.TeamRichiedenteId.HasValue)
                throw new InvalidOperationException("Il team richiedente non esiste più.");
            await VerificaDecisore(richiesta, cmd.DecisoreId);

            var assegnazione = await _dbContext.AssegnazioniTeam
                .SingleOrDefaultAsync(a => a.BarcaId == richiesta.BarcaId
                    && a.Data == richiesta.Data
                    && a.Slot == richiesta.Slot
                    && a.TeamId == richiesta.TeamRichiedenteId);
            if (assegnazione == null)
                throw new InvalidOperationException("Il team richiedente non è più assegnato allo slot richiesto.");

            var giaAssegnata = await _dbContext.AssegnazioniPersone.AnyAsync(p =>
                p.DipendenteId == richiesta.DipendenteId
                && p.NonSvolto == false
                && p.AssegnazioneTeam.Data == richiesta.Data
                && p.AssegnazioneTeam.Slot == richiesta.Slot);
            if (giaAssegnata)
                throw new InvalidOperationException("La persona è già assegnata a un team nello slot richiesto.");

            var assegnazionePersona = new AssegnazionePersona
            {
                AssegnazioneTeam = assegnazione,
                DipendenteId = richiesta.DipendenteId,
                Ruolo = richiesta.Ruolo
            };
            _dbContext.AssegnazioniPersone.Add(assegnazionePersona);
            richiesta.ConservaAssegnazioneStorica(assegnazionePersona.Id, assegnazionePersona.DipendenteId);
            richiesta.AssegnazionePersona = assegnazionePersona;
            Decidi(richiesta, StatoRichiesta.Accettata, cmd.DecisoreId, cmd.Istante);

            await _mutationGate.SalvaSlot(_dbContext,
                new ChiaveSlot(assegnazione.BarcaId, assegnazione.Data, assegnazione.Slot));
            return InDTO(richiesta);
        }

        public async Task<RichiestaDTO> Handle(RifiutaRichiestaCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // Il rifiuto conserva l'esito e chi lo ha deciso senza creare un'assegnazione.
            var richiesta = await _dbContext.Richieste.SingleAsync(r => r.Id == cmd.RichiestaId);
            VerificaStato(richiesta, StatoRichiesta.InAttesa);
            VerificaSlotFuturo(richiesta, cmd.Istante);
            if (!richiesta.TeamRichiedenteId.HasValue)
                throw new InvalidOperationException("Il team richiedente non esiste più.");
            await VerificaDecisore(richiesta, cmd.DecisoreId);

            Decidi(richiesta, StatoRichiesta.Rifiutata, cmd.DecisoreId, cmd.Istante);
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
            if (!richiesta.TeamRichiedenteId.HasValue)
                throw new InvalidOperationException("Il team richiedente non esiste più.");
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
            var richiesta = await _dbContext.Richieste.SingleAsync(r => r.Id == cmd.RichiestaId);
            VerificaStato(richiesta, StatoRichiesta.Accettata);
            VerificaSlotFuturo(richiesta, cmd.Istante);

            var assegnazionePersona = richiesta.AssegnazionePersonaId == null
                ? null
                : await _dbContext.AssegnazioniPersone
                    .Include(p => p.AssegnazioneTeam)
                    .SingleOrDefaultAsync(p => p.Id == richiesta.AssegnazionePersonaId);
            if (assegnazionePersona == null)
                throw new InvalidOperationException("L'assegnazione creata dalla richiesta non esiste più.");

            var assegnazione = assegnazionePersona.AssegnazioneTeam;
            var assegnazioneCorretta = assegnazionePersona.DipendenteId == richiesta.DipendenteId
                && assegnazione.BarcaId == richiesta.BarcaId
                && assegnazione.Data == richiesta.Data
                && assegnazione.Slot == richiesta.Slot
                && richiesta.TeamRichiedenteId.HasValue
                && assegnazione.TeamId == richiesta.TeamRichiedenteId.Value;
            if (assegnazioneCorretta == false)
                throw new InvalidOperationException("La persona è stata spostata dopo l'accettazione.");

            await _dbContext.ScollegaRichiesteDaAssegnazioni(new[] { assegnazionePersona });
            _dbContext.AssegnazioniPersone.Remove(assegnazionePersona);
            richiesta.AssegnazionePersona = null;
            richiesta.AssegnazionePersonaId = null;
            AnnullaDecisione(richiesta);
            await _mutationGate.SalvaSlot(_dbContext,
                new ChiaveSlot(assegnazione.BarcaId, assegnazione.Data, assegnazione.Slot));
            return InDTO(richiesta);
        }

        public async Task<RichiestaDTO> Handle(AnnullaRifiutoCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // L'annullamento del rifiuto riapre la richiesta senza alterare l'identità di chi l'aveva inviata.
            var richiesta = await _dbContext.Richieste.SingleAsync(r => r.Id == cmd.RichiestaId);
            VerificaStato(richiesta, StatoRichiesta.Rifiutata);
            VerificaSlotFuturo(richiesta, cmd.Istante);
            if (!richiesta.TeamRichiedenteId.HasValue)
                throw new InvalidOperationException("Il team richiedente non esiste più.");

            AnnullaDecisione(richiesta);
            await _dbContext.SaveChangesAsync();
            return InDTO(richiesta);
        }

        public async Task<ScadiRichiesteDTO> Handle(ScadiRichiesteCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            // La scadenza è esplicita e automatica: non registra un decisore né una decisione.
            var inAttesa = await _dbContext.Richieste
                .Where(r => r.Stato == StatoRichiesta.InAttesa)
                .ToListAsync();
            var scadute = inAttesa.Where(r => RichiesteTempo.DeveScadere(r, cmd.Istante)).ToList();

            foreach (var richiesta in scadute)
                richiesta.Stato = StatoRichiesta.Scaduta;

            if (scadute.Count > 0)
                await _dbContext.SaveChangesAsync();

            return new ScadiRichiesteDTO
            {
                Richieste = scadute.Select(r => new RichiestaScadutaDTO
                {
                    Id = r.Id,
                    RichiedenteId = r.RichiedenteId,
                    DestinatarioId = r.DestinatarioId,
                    Data = r.Data,
                    Slot = r.Slot
                }).ToList()
            };
        }

        private async Task VerificaDecisore(Richiesta richiesta, Guid decisoreId)
        {
            // Il supervisore può decidere ogni richiesta, mentre il capogruppo solo quelle a lui destinate.
            var decisore = await _dbContext.Utenti
                .Include(u => u.Dipendente).ThenInclude(d => d.Team)
                .SingleAsync(u => u.Id == decisoreId);

            if (decisore.IsSupervisore)
                return;

            if (decisore.Dipendente == null
                || decisore.Dipendente.Team == null
                || decisore.Dipendente.Team.CapogruppoId != decisore.Dipendente.Id
                || richiesta.DestinatarioId != decisore.Id)
                throw new InvalidOperationException("Solo il destinatario o il supervisore può decidere la richiesta.");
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
        }

        private static void AnnullaDecisione(Richiesta richiesta)
        {
            // La richiesta torna pendente solo dopo aver cancellato i dati della decisione annullata.
            richiesta.Stato = StatoRichiesta.InAttesa;
            richiesta.DecisoreId = null;
            richiesta.Decisore = null;
            richiesta.DecisaIl = null;
        }

        private static RichiestaDTO InDTO(Richiesta richiesta, System.Collections.Generic.List<string> avvisi = null) =>
            new()
            {
                Id = richiesta.Id,
                DipendenteId = richiesta.DipendenteId,
                BarcaId = richiesta.BarcaId,
                Data = richiesta.Data,
                Slot = richiesta.Slot,
                Ruolo = richiesta.Ruolo,
                TeamRichiedenteId = richiesta.TeamRichiedenteId,
                TeamRichiedenteIdStorico = richiesta.TeamRichiedenteIdStorico,
                TeamRichiedenteNomeStorico = richiesta.TeamRichiedenteNomeStorico,
                RichiedenteId = richiesta.RichiedenteId,
                DestinatarioId = richiesta.DestinatarioId,
                Stato = richiesta.Stato,
                DecisoreId = richiesta.DecisoreId,
                DecisaIl = richiesta.DecisaIl,
                AssegnazionePersonaId = richiesta.AssegnazionePersonaId,
                AssegnazionePersonaIdStorico = richiesta.AssegnazionePersonaIdStorico,
                AssegnazioneDipendenteIdStorico = richiesta.AssegnazioneDipendenteIdStorico,
                Avvisi = avvisi ?? new System.Collections.Generic.List<string>()
            };
    }
}
