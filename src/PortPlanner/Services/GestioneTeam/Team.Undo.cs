using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Pianificazione;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Services.GestioneTeam
{
    public enum TipoAnnullamentoTeam
    {
        Crea,
        Modifica,
        Elimina,
        Appartenenza
    }

    public class TeamUndoSnapshot
    {
        public TipoAnnullamentoTeam Tipo { get; set; }
        public Guid TeamId { get; set; }
        public TeamStatoSnapshot Prima { get; set; }
        public TeamStatoSnapshot Dopo { get; set; }
        public List<Guid> MembriId { get; set; } = new();
        public List<Guid> MembriDopoId { get; set; } = new();
        public List<Guid> BarcheGestiteId { get; set; } = new();
        public List<TeamAssegnazioneSnapshot> Assegnazioni { get; set; } = new();
        public List<TeamRichiestaSnapshot> Richieste { get; set; } = new();
        public Guid? DipendenteSpostatoId { get; set; }
        public long VersioneAppartenenza { get; set; }
        public TeamStatoSnapshot DestinazioneDopo { get; set; }
        public List<Guid> AvvisiId { get; set; } = new();

        public IEnumerable<Guid> ChiaviConcorrenza => new[] { TeamId, DestinazioneDopo?.Id ?? Guid.Empty,
                DipendenteSpostatoId ?? Guid.Empty }
            .Concat(MembriId)
            .Concat(MembriDopoId)
            .Concat(BarcheGestiteId)
            .Concat(Assegnazioni.Select(a => a.Id))
            .Concat(Assegnazioni.Select(a => a.BarcaId))
            .Concat(Richieste.Select(r => r.Id));
    }

    public class TeamStatoSnapshot
    {
        public Guid Versione { get; set; }
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Guid CapogruppoId { get; set; }
    }

    public class TeamAssegnazioneSnapshot
    {
        public Guid Id { get; set; }
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public OrigineAssegnazione Origine { get; set; }
        public bool NonLavorativo { get; set; }
        public long VersioneDopoEliminazione { get; set; }
        internal ChiaveSlot Chiave => new(BarcaId, Data, Slot);
        public List<TeamPersonaAssegnataSnapshot> Persone { get; set; } = new();
    }

    public class TeamPersonaAssegnataSnapshot
    {
        public Guid Id { get; set; }
        public Guid DipendenteId { get; set; }
        public Guid? TeamDipendenteDopoId { get; set; }
        public Ruolo Ruolo { get; set; }
        public bool NonSvolto { get; set; }
        public DateTimeOffset? AssegnatoIl { get; set; }
    }

    public class TeamRichiestaSnapshot
    {
        public Guid Id { get; set; }
        public Guid? TeamRichiedenteId { get; set; }
        public Guid? TeamRichiedenteIdDopo { get; set; }
        public Guid TeamRichiedenteIdStorico { get; set; }
        public string TeamRichiedenteNomeStorico { get; set; }
        public Guid? AssegnazionePersonaId { get; set; }
        public Guid? AssegnazionePersonaIdDopo { get; set; }
        public Guid? AssegnazionePersonaIdStorico { get; set; }
        public Guid? AssegnazioneDipendenteIdStorico { get; set; }
        public StatoRichiesta Stato { get; set; }
        public Guid DipendenteId { get; set; }
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Ruolo Ruolo { get; set; }
    }

    public class AnnullaOperazioneTeamCommand
    {
        public TeamUndoSnapshot Snapshot { get; set; }
    }

    public enum EsitoErroreUndoTeam
    {
        StatoInvariato,
        RipristinoApplicato,
        Indeterminato
    }

    public sealed class ScritturaUndoTeamException(EsitoErroreUndoTeam esito, Exception causa)
        : Exception("Errore di scrittura durante l'annullamento del team.", causa)
    {
        public EsitoErroreUndoTeam Esito { get; } = esito;
    }

    public partial class TeamService
    {
        public async Task Handle(AnnullaOperazioneTeamCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            await AnnullaSnapshot(cmd.Snapshot ?? throw new OperazioneNonConsentitaException("Lo snapshot di annullamento non è valido."));
        }

        public async Task<bool> AnnullaConToken(Func<TeamUndoSnapshot> acquisisciSnapshot, Action consumaToken)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var snapshot = acquisisciSnapshot();
            if (snapshot == null)
                return false;

            try
            {
                await AnnullaSnapshot(snapshot);
            }
            catch (ScritturaUndoTeamException ex) when (ex.Esito != EsitoErroreUndoTeam.StatoInvariato)
            {
                consumaToken();
                throw;
            }

            consumaToken();
            return true;
        }

        private async Task AnnullaSnapshot(TeamUndoSnapshot snapshot)
        {
            switch (snapshot.Tipo)
            {
                case TipoAnnullamentoTeam.Crea:
                    await AnnullaCreazione(snapshot);
                    break;
                case TipoAnnullamentoTeam.Modifica:
                    await AnnullaModifica(snapshot);
                    break;
                case TipoAnnullamentoTeam.Elimina:
                    await AnnullaEliminazione(snapshot);
                    break;
                case TipoAnnullamentoTeam.Appartenenza:
                    await AnnullaAppartenenza(snapshot);
                    break;
                default:
                    throw new OperazioneNonConsentitaException("Il tipo di annullamento non è riconosciuto.");
            }
        }

        private async Task AnnullaCreazione(TeamUndoSnapshot snapshot)
        {
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == snapshot.TeamId && t.DataArchiviazione == null);
            if (team == null || !StessoStato(team, snapshot.Dopo) || !await VersioneCorrente(snapshot.Dopo)
                || !team.Membri.Select(m => m.Id).OrderBy(id => id).SequenceEqual(snapshot.MembriDopoId.OrderBy(id => id)))
                throw new OperazioneNonConsentitaException("Il team è stato modificato dopo la creazione: annullamento non applicato.");

            if (await _dbContext.AssegnazioniTeam.AnyAsync(a => a.TeamId == team.Id)
                || await _dbContext.GestioniBarche.AnyAsync(g => g.TeamGestoreId == team.Id)
                || await _dbContext.Richieste.AnyAsync(r => r.TeamRichiedenteId == team.Id))
                throw new OperazioneNonConsentitaException("Il team ha acquisito dati collegati: annullamento non applicato.");

            var leader = await _dbContext.Dipendenti.SingleAsync(d => d.Id == team.CapogruppoId);
            if (leader.TeamId != team.Id)
                throw new OperazioneNonConsentitaException("Il capogruppo è stato assegnato a un altro team: annullamento non applicato.");

            leader.TeamId = null;
            _dbContext.Team.Remove(team);
            await SalvaUndoAppartenenze(new[] { leader.Id });
        }

        private async Task AnnullaModifica(TeamUndoSnapshot snapshot)
        {
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == snapshot.TeamId && t.DataArchiviazione == null);
            if (team == null || !StessoStato(team, snapshot.Dopo) || !await VersioneCorrente(snapshot.Dopo)
                || !team.Membri.Select(m => m.Id).OrderBy(id => id).SequenceEqual(snapshot.MembriId.OrderBy(id => id)))
                throw new OperazioneNonConsentitaException("Il team è stato modificato dopo il salvataggio: annullamento non applicato.");

            team.Versione = Guid.NewGuid();
            team.Nome = snapshot.Prima.Nome;
            team.CapogruppoId = snapshot.Prima.CapogruppoId;
            await SalvaUndo();
        }

        private async Task AnnullaEliminazione(TeamUndoSnapshot snapshot)
        {
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == snapshot.TeamId);
            if (team == null || team.DataArchiviazione == null || !StessoStato(team, snapshot.Dopo)
                || !await VersioneCorrente(snapshot.Dopo) || team.Membri.Count > 0)
                throw new OperazioneNonConsentitaException("Il team è stato modificato dopo l'eliminazione: annullamento non applicato.");

            var membri = await _dbContext.Dipendenti
                .Where(d => snapshot.MembriId.Contains(d.Id))
                .ToListAsync();
            if (membri.Count != snapshot.MembriId.Count || membri.Any(m => m.TeamId
                != (m.Id == snapshot.DipendenteSpostatoId ? snapshot.DestinazioneDopo?.Id : null)))
                throw new OperazioneNonConsentitaException("Uno o più membri sono stati eliminati o assegnati a un altro team.");

            var barche = await _dbContext.GestioniBarche
                .Where(g => snapshot.BarcheGestiteId.Contains(g.BarcaId))
                .ToListAsync();
            var barcheEsistenti = await _dbContext.Barche
                .CountAsync(b => snapshot.BarcheGestiteId.Contains(b.Id));
            if (barche.Count != snapshot.BarcheGestiteId.Count || barcheEsistenti != snapshot.BarcheGestiteId.Count
                || barche.Any(g => g.TeamGestoreId != null))
                throw new OperazioneNonConsentitaException("Una barca gestita è stata eliminata o assegnata a un altro team.");

            var slotRipristinati = new HashSet<(Guid, DateOnly, Slot)>();
            var assegnazioniRipristinate = new HashSet<Guid>();
            var personeRipristinate = new HashSet<(Guid, DateOnly, Slot)>();
            var assegnazioniPersone = new Dictionary<Guid, (TeamAssegnazioneSnapshot Slot, TeamPersonaAssegnataSnapshot Persona)>();
            foreach (var assegnazione in snapshot.Assegnazioni)
            {
                if (!slotRipristinati.Add((assegnazione.BarcaId, assegnazione.Data, assegnazione.Slot))
                    || !assegnazioniRipristinate.Add(assegnazione.Id) || !Enum.IsDefined(assegnazione.Slot))
                    throw new OperazioneNonConsentitaException("Lo snapshot contiene slot incompatibili.");
                if (TeamMutationGate.Shared.VersioneSlot(assegnazione.BarcaId, assegnazione.Data, assegnazione.Slot)
                    != assegnazione.VersioneDopoEliminazione)
                    throw new OperazioneNonConsentitaException("Uno slot è stato modificato dopo l'eliminazione: annullamento non applicato.");
                if (await _dbContext.AssegnazioniTeam.AnyAsync(a => a.Id == assegnazione.Id)
                    || await _dbContext.AssegnazioniTeam.AnyAsync(a => a.BarcaId == assegnazione.BarcaId
                        && a.Data == assegnazione.Data && a.Slot == assegnazione.Slot))
                    throw new OperazioneNonConsentitaException("Uno slot è stato assegnato dopo l'eliminazione: annullamento non applicato.");
                if (!await _dbContext.Barche.AnyAsync(b => b.Id == assegnazione.BarcaId
                        && b.Arrivo <= assegnazione.Data && b.Partenza >= assegnazione.Data)
                    || await _dbContext.SlotNonLavorativi.AnyAsync(b => b.BarcaId == assegnazione.BarcaId
                        && b.Data == assegnazione.Data && b.Slot == assegnazione.Slot) != assegnazione.NonLavorativo)
                    throw new OperazioneNonConsentitaException("Una barca o una persona dello slot non è più disponibile.");
                var occupati = await PianificazioneService.OccupatiAltrove(
                    _dbContext, assegnazione.BarcaId, assegnazione.Data, assegnazione.Slot);
                foreach (var persona in assegnazione.Persone)
                {
                    if (!personeRipristinate.Add((persona.DipendenteId, assegnazione.Data, assegnazione.Slot))
                        || !assegnazioniPersone.TryAdd(persona.Id, (assegnazione, persona))
                        || occupati.ContainsKey(persona.DipendenteId)
                        || !await _dbContext.Dipendenti.AnyAsync(d => d.Id == persona.DipendenteId
                            && d.TeamId == persona.TeamDipendenteDopoId)
                        || await _dbContext.AssegnazioniPersone.AnyAsync(p => p.Id == persona.Id))
                        throw new OperazioneNonConsentitaException("Una persona dello slot è già stata assegnata altrove.");
                }
            }

            var richieste = await _dbContext.Richieste
                .Where(r => snapshot.Richieste.Select(s => s.Id).Contains(r.Id))
                .ToListAsync();
            if (richieste.Count != snapshot.Richieste.Count)
                throw new OperazioneNonConsentitaException("Una richiesta storica non è più disponibile.");
            foreach (var richiesta in richieste)
            {
                var stato = snapshot.Richieste.Single(s => s.Id == richiesta.Id);
                if (richiesta.TeamRichiedenteId != stato.TeamRichiedenteIdDopo
                    || richiesta.Stato != stato.Stato
                    || richiesta.TeamRichiedenteIdStorico != stato.TeamRichiedenteIdStorico
                    || richiesta.TeamRichiedenteNomeStorico != stato.TeamRichiedenteNomeStorico
                    || richiesta.AssegnazionePersonaId != stato.AssegnazionePersonaIdDopo
                    || richiesta.AssegnazionePersonaIdStorico != stato.AssegnazionePersonaIdStorico
                    || richiesta.AssegnazioneDipendenteIdStorico != stato.AssegnazioneDipendenteIdStorico
                    || richiesta.DipendenteId != stato.DipendenteId
                    || richiesta.BarcaId != stato.BarcaId
                    || richiesta.Data != stato.Data
                    || richiesta.Slot != stato.Slot
                    || richiesta.Ruolo != stato.Ruolo)
                    throw new OperazioneNonConsentitaException("Una richiesta è cambiata dopo l'eliminazione: annullamento non applicato.");
                if (stato.AssegnazionePersonaId.HasValue
                    && await _dbContext.Richieste.AnyAsync(r => r.Id != richiesta.Id && r.AssegnazionePersonaId == stato.AssegnazionePersonaId))
                    throw new OperazioneNonConsentitaException("Il collegamento storico all'assegnazione è già stato riutilizzato.");
                if (stato.AssegnazionePersonaId is Guid id && id != stato.AssegnazionePersonaIdDopo
                    && ((stato.TeamRichiedenteId.HasValue && stato.TeamRichiedenteId != snapshot.TeamId)
                        || !assegnazioniPersone.TryGetValue(id, out var originale)
                        || originale.Persona.DipendenteId != richiesta.DipendenteId
                        || originale.Persona.Ruolo != richiesta.Ruolo
                        || originale.Slot.BarcaId != richiesta.BarcaId
                        || originale.Slot.Data != richiesta.Data || originale.Slot.Slot != richiesta.Slot))
                    throw new OperazioneNonConsentitaException("Il collegamento alla persona nello slot non è compatibile.");
            }

            var leader = membri.SingleOrDefault(m => m.Id == snapshot.Prima.CapogruppoId);
            if (leader == null)
                throw new OperazioneNonConsentitaException("Il capogruppo originale non è più disponibile.");

            if (snapshot.DipendenteSpostatoId.HasValue)
            {
                if (leader.TipoContratto != TipoContratto.AContratto)
                    throw new OperazioneNonConsentitaException("Il capogruppo originale non è più idoneo.");
                await PreparaUndoAppartenenza(snapshot, leader);
            }

            // Tutti i conflitti sono stati verificati: il team archiviato viene riattivato in un unico passaggio.
            team.DataArchiviazione = null;
            team.Versione = Guid.NewGuid();
            team.Nome = snapshot.Prima.Nome;
            team.CapogruppoId = snapshot.Prima.CapogruppoId;
            team.Capogruppo = leader;
            foreach (var membro in membri)
            {
                membro.TeamId = team.Id;
                membro.Team = team;
            }

            foreach (var barca in barche)
                barca.TeamGestoreId = team.Id;

            foreach (var assegnazione in snapshot.Assegnazioni)
            {
                var entita = new AssegnazioneTeam
                {
                    Id = assegnazione.Id,
                    BarcaId = assegnazione.BarcaId,
                    Data = assegnazione.Data,
                    Slot = assegnazione.Slot,
                    TeamId = team.Id,
                    Origine = assegnazione.Origine
                };
                _dbContext.AssegnazioniTeam.Add(entita);
                foreach (var persona in assegnazione.Persone)
                {
                    _dbContext.AssegnazioniPersone.Add(new AssegnazionePersona
                    {
                        Id = persona.Id,
                        AssegnazioneTeam = entita,
                        AssegnazioneTeamId = entita.Id,
                        DipendenteId = persona.DipendenteId,
                        Ruolo = persona.Ruolo,
                        NonSvolto = persona.NonSvolto,
                        AssegnatoIl = persona.AssegnatoIl
                    });
                }
            }

            foreach (var richiesta in richieste)
            {
                var stato = snapshot.Richieste.Single(s => s.Id == richiesta.Id);
                if (stato.TeamRichiedenteId == team.Id)
                {
                    richiesta.TeamRichiedente = team;
                    richiesta.TeamRichiedenteId = team.Id;
                }
                richiesta.AssegnazionePersonaId = stato.AssegnazionePersonaId;
            }

            await TeamMutationGate.Shared.SalvaSlot(snapshot.Assegnazioni.Select(a => a.Chiave),
                () => SalvaUndoAppartenenze(snapshot.MembriId));
        }

        private async Task AnnullaAppartenenza(TeamUndoSnapshot snapshot)
        {
            var persona = await _dbContext.Dipendenti.SingleOrDefaultAsync(d => d.Id == snapshot.DipendenteSpostatoId);
            Team provenienza = null;
            if (snapshot.Dopo != null)
            {
                provenienza = await CaricaTeamPerUndo(snapshot.Dopo);
                if (snapshot.Prima.CapogruppoId == snapshot.DipendenteSpostatoId
                    && persona?.TipoContratto != TipoContratto.AContratto)
                    throw new OperazioneNonConsentitaException("Il capogruppo originale non è più idoneo.");
            }

            await PreparaUndoAppartenenza(snapshot, persona);
            if (provenienza != null)
            {
                provenienza.CapogruppoId = snapshot.Prima.CapogruppoId;
                provenienza.Versione = Guid.NewGuid();
            }
            persona.TeamId = provenienza?.Id;
            persona.Team = provenienza;
            await SalvaUndoAppartenenze(new[] { persona.Id });
        }

        private async Task PreparaUndoAppartenenza(TeamUndoSnapshot snapshot, Dipendente persona)
        {
            var destinazioneId = snapshot.DestinazioneDopo?.Id;
            if (persona == null || persona.TeamId != destinazioneId
                || !await _dbContext.Dipendenti.AnyAsync(d => d.Id == persona.Id && d.TeamId == destinazioneId)
                || TeamMutationGate.Shared.VersioneAppartenenza(persona.Id) != snapshot.VersioneAppartenenza)
                throw new OperazioneNonConsentitaException("L'appartenenza del lavoratore è cambiata.");
            var destinazione = snapshot.DestinazioneDopo == null ? null : await CaricaTeamPerUndo(snapshot.DestinazioneDopo);
            var avvisi = await _dbContext.Avvisi.Where(a => snapshot.AvvisiId.Contains(a.Id)).ToListAsync();
            if (destinazione != null)
                destinazione.Versione = Guid.NewGuid();
            _dbContext.Avvisi.RemoveRange(avvisi);
        }

        private async Task SalvaUndoAppartenenze(IEnumerable<Guid> dipendenti)
        {
            try
            {
                await SalvaUndo();
            }
            catch (ScritturaUndoTeamException ex) when (ex.Esito != EsitoErroreUndoTeam.StatoInvariato)
            {
                foreach (var id in dipendenti)
                    TeamMutationGate.Shared.RegistraAppartenenza(id);
                throw;
            }
            foreach (var id in dipendenti)
                TeamMutationGate.Shared.RegistraAppartenenza(id);
        }

        private async Task<Team> CaricaTeamPerUndo(TeamStatoSnapshot stato)
        {
            var team = await _dbContext.Team.SingleOrDefaultAsync(t => t.Id == stato.Id && t.DataArchiviazione == null);
            if (team == null || !StessoStato(team, stato) || !await VersioneCorrente(stato))
                throw new OperazioneNonConsentitaException("Uno dei team è cambiato: annullamento non applicato.");
            return team;
        }

        private async Task SalvaUndo()
        {
            _dbContext.ChangeTracker.CascadeChanges();
            var righe = new List<RigaUndo>();
            foreach (var voce in _dbContext.ChangeTracker.Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                var prima = await voce.GetDatabaseValuesAsync();
                var dopo = voce.State == EntityState.Deleted ? null : voce.CurrentValues.Clone();
                if (voce.State == EntityState.Modified && prima != null)
                {
                    foreach (var proprieta in prima.Properties.Where(p => !voce.Property(p.Name).IsModified))
                        dopo[proprieta] = prima[proprieta];
                }
                righe.Add(new RigaUndo { Voce = voce, Prima = prima, Dopo = dopo });
            }

            try
            {
                await _dbContext.SaveChangesAsync();
            }
            catch (Exception erroreScrittura)
            {
                EsitoErroreUndoTeam esito;
                try
                {
                    var invariato = true;
                    var applicato = true;
                    foreach (var riga in righe)
                    {
                        // I valori del database sono letti per chiave senza materializzare l’entità tracciata.
                        var osservato = await riga.Voce.GetDatabaseValuesAsync();
                        invariato &= ValoriUguali(osservato, riga.Prima);
                        applicato &= ValoriUguali(osservato, riga.Dopo);
                    }
                    esito = invariato ? EsitoErroreUndoTeam.StatoInvariato
                        : applicato ? EsitoErroreUndoTeam.RipristinoApplicato : EsitoErroreUndoTeam.Indeterminato;
                }
                catch (Exception erroreVerifica)
                {
                    throw new ScritturaUndoTeamException(EsitoErroreUndoTeam.Indeterminato,
                        new AggregateException(erroreScrittura, erroreVerifica));
                }
                throw new ScritturaUndoTeamException(esito, erroreScrittura);
            }
        }

        private sealed class RigaUndo
        {
            public EntityEntry Voce { get; set; }
            public PropertyValues Prima { get; set; }
            public PropertyValues Dopo { get; set; }
        }

        private static bool ValoriUguali(PropertyValues osservati, PropertyValues attesi) =>
            osservati == null || attesi == null ? osservati == attesi
                : attesi.Properties.All(p => p.GetValueComparer().Equals(osservati[p], attesi[p]));

        private Task<bool> VersioneCorrente(TeamStatoSnapshot stato) =>
            _dbContext.Team.AnyAsync(t => t.Id == stato.Id && t.Versione == stato.Versione);

        private static bool StessoStato(PortPlanner.Services.Shared.Team team, TeamStatoSnapshot stato) =>
            stato != null && team.Id == stato.Id && team.Versione == stato.Versione && team.Nome == stato.Nome && team.CapogruppoId == stato.CapogruppoId;
    }
}
