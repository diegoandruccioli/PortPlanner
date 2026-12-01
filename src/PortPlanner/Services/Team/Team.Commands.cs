using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Services.GestioneTeam
{
    public class CreaTeamCommand
    {
        public string Nome { get; set; }
        public Guid CapogruppoId { get; set; }
        public TeamUndoSnapshot Ripristino { get; set; }
    }

    public class ModificaTeamCommand
    {
        public Guid TeamId { get; set; }
        public string Nome { get; set; }
        public Guid CapogruppoId { get; set; }
        public TeamUndoSnapshot Ripristino { get; set; }
    }

    public class EliminaTeamCommand
    {
        public Guid TeamId { get; set; }
        public DateTimeOffset Istante { get; set; }
        public TeamUndoSnapshot Ripristino { get; set; }
    }

    public partial class TeamService
    {
        public async Task<Team> Handle(CreaTeamCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            var nome = ValidaNome(cmd.Nome);
            var capogruppo = await _dbContext.Dipendenti.SingleOrDefaultAsync(d => d.Id == cmd.CapogruppoId);
            if (capogruppo == null)
                throw new InvalidOperationException("Seleziona un capogruppo tra i lavoratori disponibili.");
            if (capogruppo.TeamId != null)
                throw new InvalidOperationException("Il capogruppo scelto appartiene già a un team.");

            var team = new Team { Id = Guid.NewGuid(), Nome = nome, Capogruppo = capogruppo, CapogruppoId = capogruppo.Id };
            capogruppo.Team = team;
            capogruppo.TeamId = team.Id;
            _dbContext.Team.Add(team);
            await _dbContext.SaveChangesAsync();
            cmd.Ripristino = new TeamUndoSnapshot
            {
                Tipo = TipoAnnullamentoTeam.Crea,
                TeamId = team.Id,
                Dopo = new TeamStatoSnapshot { Id = team.Id, Nome = team.Nome, CapogruppoId = team.CapogruppoId },
                MembriDopoId = new() { capogruppo.Id }
            };
            return team;
        }

        public async Task<Team> Handle(ModificaTeamCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            var nome = ValidaNome(cmd.Nome);
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == cmd.TeamId);
            if (team == null)
                throw new InvalidOperationException("Il team selezionato non esiste più.");
            if (!team.Membri.Any(d => d.Id == cmd.CapogruppoId))
                throw new InvalidOperationException("Il nuovo capogruppo deve appartenere al team.");

            cmd.Ripristino = new TeamUndoSnapshot
            {
                Tipo = TipoAnnullamentoTeam.Modifica,
                TeamId = team.Id,
                Prima = new TeamStatoSnapshot { Id = team.Id, Nome = team.Nome, CapogruppoId = team.CapogruppoId },
                MembriId = team.Membri.Select(m => m.Id).ToList()
            };
            team.Nome = nome;
            team.CapogruppoId = cmd.CapogruppoId;
            await _dbContext.SaveChangesAsync();
            cmd.Ripristino.Dopo = new TeamStatoSnapshot { Id = team.Id, Nome = team.Nome, CapogruppoId = team.CapogruppoId };
            return team;
        }

        public async Task<string> Handle(EliminaTeamCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == cmd.TeamId);
            if (team == null)
                throw new InvalidOperationException("Il team selezionato non esiste più.");

            var nome = team.Nome;
            var richieste = await _dbContext.Richieste
                .Where(r => r.TeamRichiedenteId == team.Id)
                .ToListAsync();
            var richiesteScaduteOra = richieste.Where(r => RichiesteTempo.DeveScadere(r, cmd.Istante)).ToList();
            var richiesteAncoraModificabili = richieste.Where(r =>
                (r.Stato == StatoRichiesta.InAttesa && !RichiesteTempo.DeveScadere(r, cmd.Istante))
                || ((r.Stato == StatoRichiesta.Accettata || r.Stato == StatoRichiesta.Rifiutata)
                    && RichiesteTempo.InizioSlot(r.Data, r.Slot) > cmd.Istante)).ToList();
            if (richiesteAncoraModificabili.Count > 0)
                throw new InvalidOperationException("Non è possibile eliminare il team mentre ha richieste future ancora modificabili.");

            var assegnazioni = await _dbContext.AssegnazioniTeam
                .Include(a => a.Persone)
                .Where(a => a.TeamId == team.Id)
                .ToListAsync();
            var assegnazioniId = assegnazioni.Select(a => a.Id).ToList();
            var barcheGestite = await _dbContext.GestioniBarche
                .Where(g => g.TeamGestoreId == team.Id)
                .Select(g => g.BarcaId)
                .ToListAsync();
            var idPersoneAssegnate = await _dbContext.AssegnazioniPersone
                .Where(p => assegnazioniId.Contains(p.AssegnazioneTeamId))
                .Select(p => p.Id)
                .ToListAsync();

            cmd.Ripristino = new TeamUndoSnapshot
            {
                Tipo = TipoAnnullamentoTeam.Elimina,
                TeamId = team.Id,
                Prima = new TeamStatoSnapshot { Id = team.Id, Nome = team.Nome, CapogruppoId = team.CapogruppoId },
                MembriId = team.Membri.Select(m => m.Id).ToList(),
                BarcheGestiteId = barcheGestite,
                Assegnazioni = assegnazioni.Select(a => new TeamAssegnazioneSnapshot
                {
                    Id = a.Id,
                    BarcaId = a.BarcaId,
                    Data = a.Data,
                    Slot = a.Slot,
                    Origine = a.Origine,
                    Persone = a.Persone.Select(p => new TeamPersonaAssegnataSnapshot
                    {
                        Id = p.Id,
                        DipendenteId = p.DipendenteId,
                        Ruolo = p.Ruolo,
                        NonSvolto = p.NonSvolto
                    }).ToList()
                }).ToList(),
                Richieste = richieste.Select(r => new TeamRichiestaSnapshot
                {
                    Id = r.Id,
                    TeamRichiedenteId = r.TeamRichiedenteId,
                    TeamRichiedenteIdStorico = r.TeamRichiedenteIdStorico == Guid.Empty ? team.Id : r.TeamRichiedenteIdStorico,
                    TeamRichiedenteNomeStorico = r.TeamRichiedenteNomeStorico ?? team.Nome,
                    AssegnazionePersonaId = r.AssegnazionePersonaId,
                    AssegnazionePersonaIdDopo = r.AssegnazionePersonaId.HasValue && idPersoneAssegnate.Contains(r.AssegnazionePersonaId.Value)
                        ? null
                        : r.AssegnazionePersonaId,
                    Stato = richiesteScaduteOra.Contains(r) ? StatoRichiesta.Scaduta : r.Stato,
                    DipendenteId = r.DipendenteId,
                    BarcaId = r.BarcaId,
                    Data = r.Data,
                    Slot = r.Slot,
                    Ruolo = r.Ruolo
                }).ToList()
            };

            // I vecchi record vengono completati prima di scollegare il riferimento operativo.
            foreach (var richiesta in richieste)
            {
                if (richiesta.TeamRichiedenteIdStorico == Guid.Empty)
                    richiesta.TeamRichiedenteIdStorico = team.Id;
                if (string.IsNullOrWhiteSpace(richiesta.TeamRichiedenteNomeStorico))
                    richiesta.TeamRichiedenteNomeStorico = team.Nome;
                richiesta.TeamRichiedenteId = null;
                richiesta.TeamRichiedente = null;
                if (richiesteScaduteOra.Contains(richiesta))
                    richiesta.Stato = StatoRichiesta.Scaduta;
                if (richiesta.AssegnazionePersonaId.HasValue && idPersoneAssegnate.Contains(richiesta.AssegnazionePersonaId.Value))
                {
                    richiesta.AssegnazionePersonaId = null;
                    richiesta.AssegnazionePersona = null;
                }
            }

            foreach (var membro in team.Membri)
                membro.TeamId = null;

            var gestioni = await _dbContext.GestioniBarche
                .Where(g => g.TeamGestoreId == team.Id)
                .ToListAsync();
            foreach (var gestione in gestioni)
                gestione.TeamGestoreId = null;

            var personeAssegnate = await _dbContext.AssegnazioniPersone
                .Where(p => assegnazioniId.Contains(p.AssegnazioneTeamId))
                .ToListAsync();
            _dbContext.AssegnazioniPersone.RemoveRange(personeAssegnate);
            _dbContext.AssegnazioniTeam.RemoveRange(assegnazioni);
            _dbContext.Team.Remove(team);
            await _dbContext.SaveChangesAsync();
            return nome;
        }

        private static string ValidaNome(string nome)
        {
            if (string.IsNullOrWhiteSpace(nome))
                throw new InvalidOperationException("Il nome del team è obbligatorio.");

            return nome.Trim();
        }
    }
}
