using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;

namespace PortPlanner.Services.GestioneTeam
{
    public enum TipoAnnullamentoTeam
    {
        Crea,
        Modifica,
        Elimina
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

        public IEnumerable<Guid> ChiaviConcorrenza => new[] { TeamId }
            .Concat(MembriId)
            .Concat(MembriDopoId)
            .Concat(BarcheGestiteId)
            .Concat(Assegnazioni.Select(a => a.Id))
            .Concat(Assegnazioni.Select(a => a.BarcaId))
            .Concat(Richieste.Select(r => r.Id));
    }

    public class TeamStatoSnapshot
    {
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
        public List<TeamPersonaAssegnataSnapshot> Persone { get; set; } = new();
    }

    public class TeamPersonaAssegnataSnapshot
    {
        public Guid Id { get; set; }
        public Guid DipendenteId { get; set; }
        public Ruolo Ruolo { get; set; }
        public bool NonSvolto { get; set; }
    }

    public class TeamRichiestaSnapshot
    {
        public Guid Id { get; set; }
        public Guid? TeamRichiedenteId { get; set; }
        public Guid TeamRichiedenteIdStorico { get; set; }
        public string TeamRichiedenteNomeStorico { get; set; }
        public Guid? AssegnazionePersonaId { get; set; }
        public Guid? AssegnazionePersonaIdDopo { get; set; }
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

    public partial class TeamService
    {
        public async System.Threading.Tasks.Task Handle(AnnullaOperazioneTeamCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            var snapshot = cmd.Snapshot ?? throw new InvalidOperationException("Lo snapshot di annullamento non è valido.");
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
                default:
                    throw new InvalidOperationException("Il tipo di annullamento non è riconosciuto.");
            }
        }

        private async System.Threading.Tasks.Task AnnullaCreazione(TeamUndoSnapshot snapshot)
        {
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == snapshot.TeamId);
            if (team == null || !StessoStato(team, snapshot.Dopo)
                || !team.Membri.Select(m => m.Id).OrderBy(id => id).SequenceEqual(snapshot.MembriDopoId.OrderBy(id => id)))
                throw new InvalidOperationException("Il team è stato modificato dopo la creazione: annullamento non applicato.");

            if (await _dbContext.AssegnazioniTeam.AnyAsync(a => a.TeamId == team.Id)
                || await _dbContext.GestioniBarche.AnyAsync(g => g.TeamGestoreId == team.Id)
                || await _dbContext.Richieste.AnyAsync(r => r.TeamRichiedenteId == team.Id))
                throw new InvalidOperationException("Il team ha acquisito dati collegati: annullamento non applicato.");

            var leader = await _dbContext.Dipendenti.SingleAsync(d => d.Id == team.CapogruppoId);
            if (leader.TeamId != team.Id)
                throw new InvalidOperationException("Il capogruppo è stato assegnato a un altro team: annullamento non applicato.");

            leader.TeamId = null;
            _dbContext.Team.Remove(team);
            await _dbContext.SaveChangesAsync();
        }

        private async System.Threading.Tasks.Task AnnullaModifica(TeamUndoSnapshot snapshot)
        {
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == snapshot.TeamId);
            if (team == null || !StessoStato(team, snapshot.Dopo)
                || !team.Membri.Select(m => m.Id).OrderBy(id => id).SequenceEqual(snapshot.MembriId.OrderBy(id => id)))
                throw new InvalidOperationException("Il team è stato modificato dopo il salvataggio: annullamento non applicato.");

            team.Nome = snapshot.Prima.Nome;
            team.CapogruppoId = snapshot.Prima.CapogruppoId;
            await _dbContext.SaveChangesAsync();
        }

        private async System.Threading.Tasks.Task AnnullaEliminazione(TeamUndoSnapshot snapshot)
        {
            if (await _dbContext.Team.AnyAsync(t => t.Id == snapshot.TeamId))
                throw new InvalidOperationException("Esiste già un team con l'identità da ripristinare.");

            var membri = await _dbContext.Dipendenti
                .Where(d => snapshot.MembriId.Contains(d.Id))
                .ToListAsync();
            if (membri.Count != snapshot.MembriId.Count || membri.Any(m => m.TeamId != null))
                throw new InvalidOperationException("Uno o più membri sono stati eliminati o assegnati a un altro team.");

            var barche = await _dbContext.GestioniBarche
                .Where(g => snapshot.BarcheGestiteId.Contains(g.BarcaId))
                .ToListAsync();
            var barcheEsistenti = await _dbContext.Barche
                .CountAsync(b => snapshot.BarcheGestiteId.Contains(b.Id));
            if (barche.Count != snapshot.BarcheGestiteId.Count || barcheEsistenti != snapshot.BarcheGestiteId.Count
                || barche.Any(g => g.TeamGestoreId != null))
                throw new InvalidOperationException("Una barca gestita è stata eliminata o assegnata a un altro team.");

            foreach (var assegnazione in snapshot.Assegnazioni)
            {
                if (await _dbContext.AssegnazioniTeam.AnyAsync(a => a.Id == assegnazione.Id)
                    || await _dbContext.AssegnazioniTeam.AnyAsync(a => a.BarcaId == assegnazione.BarcaId
                        && a.Data == assegnazione.Data && a.Slot == assegnazione.Slot))
                    throw new InvalidOperationException("Uno slot è stato assegnato dopo l'eliminazione: annullamento non applicato.");
                if (!await _dbContext.Barche.AnyAsync(b => b.Id == assegnazione.BarcaId)
                    || await _dbContext.Dipendenti.CountAsync(d => assegnazione.Persone.Select(p => p.DipendenteId).Contains(d.Id)) != assegnazione.Persone.Count)
                    throw new InvalidOperationException("Una barca o una persona dello slot non è più disponibile.");
                foreach (var persona in assegnazione.Persone)
                    if (await _dbContext.AssegnazioniPersone.AnyAsync(p => p.Id == persona.Id))
                        throw new InvalidOperationException("Una persona dello slot è già stata assegnata altrove.");
            }

            var richieste = await _dbContext.Richieste
                .Where(r => snapshot.Richieste.Select(s => s.Id).Contains(r.Id))
                .ToListAsync();
            if (richieste.Count != snapshot.Richieste.Count)
                throw new InvalidOperationException("Una richiesta storica non è più disponibile.");
            foreach (var richiesta in richieste)
            {
                var stato = snapshot.Richieste.Single(s => s.Id == richiesta.Id);
                if (richiesta.TeamRichiedenteId != null
                    || richiesta.Stato != stato.Stato
                    || richiesta.TeamRichiedenteIdStorico != stato.TeamRichiedenteIdStorico
                    || richiesta.TeamRichiedenteNomeStorico != stato.TeamRichiedenteNomeStorico
                    || richiesta.AssegnazionePersonaId != stato.AssegnazionePersonaIdDopo
                    || richiesta.DipendenteId != stato.DipendenteId
                    || richiesta.BarcaId != stato.BarcaId
                    || richiesta.Data != stato.Data
                    || richiesta.Slot != stato.Slot
                    || richiesta.Ruolo != stato.Ruolo)
                    throw new InvalidOperationException("Una richiesta è cambiata dopo l'eliminazione: annullamento non applicato.");
                if (stato.AssegnazionePersonaId.HasValue
                    && await _dbContext.Richieste.AnyAsync(r => r.Id != richiesta.Id && r.AssegnazionePersonaId == stato.AssegnazionePersonaId))
                    throw new InvalidOperationException("Il collegamento storico all'assegnazione è già stato riutilizzato.");
            }

            var leader = membri.SingleOrDefault(m => m.Id == snapshot.Prima.CapogruppoId);
            if (leader == null)
                throw new InvalidOperationException("Il capogruppo originale non è più disponibile.");

            // Tutti i conflitti sono stati verificati: le modifiche vengono salvate in un unico passaggio.
            var team = new PortPlanner.Domain.Team
            {
                Id = snapshot.TeamId,
                Nome = snapshot.Prima.Nome,
                CapogruppoId = snapshot.Prima.CapogruppoId,
                Capogruppo = leader,
                Membri = membri
            };
            foreach (var membro in membri)
                membro.TeamId = team.Id;
            _dbContext.Team.Add(team);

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
                        NonSvolto = persona.NonSvolto
                    });
                }
            }

            foreach (var richiesta in richieste)
            {
                var stato = snapshot.Richieste.Single(s => s.Id == richiesta.Id);
                richiesta.TeamRichiedente = team;
                richiesta.TeamRichiedenteId = team.Id;
                richiesta.AssegnazionePersonaId = stato.AssegnazionePersonaId;
            }

            await _dbContext.SaveChangesAsync();
        }

        private static bool StessoStato(PortPlanner.Domain.Team team, TeamStatoSnapshot stato) =>
            stato != null && team.Id == stato.Id && team.Nome == stato.Nome && team.CapogruppoId == stato.CapogruppoId;
    }
}
