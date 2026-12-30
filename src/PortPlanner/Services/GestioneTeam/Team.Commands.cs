using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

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
        public required DateTimeOffset Istante { get; set; }
        public TeamUndoSnapshot Ripristino { get; set; }
    }

    public class EsitoTeamDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
    }

    public partial class TeamService
    {
        public async Task<EsitoTeamDTO> Handle(CreaTeamCommand cmd, Action<TeamUndoSnapshot> dopoSalvataggio = null)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var nome = ValidaNome(cmd.Nome);
            var capogruppo = await _dbContext.Dipendenti.SingleOrDefaultAsync(d => d.Id == cmd.CapogruppoId);
            if (capogruppo == null)
                throw new OperazioneNonConsentitaException("Seleziona un capogruppo tra i lavoratori disponibili.");
            if (capogruppo.TeamId != null)
                throw new OperazioneNonConsentitaException("Il capogruppo scelto appartiene già a un team.");
            VerificaContrattoCapogruppo(capogruppo);

            var team = new Team { Id = Guid.NewGuid(), Versione = Guid.NewGuid(), Nome = nome, Capogruppo = capogruppo, CapogruppoId = capogruppo.Id };
            capogruppo.Team = team;
            capogruppo.TeamId = team.Id;
            _dbContext.Team.Add(team);
            TeamMutationGate.Shared.RegistraAppartenenza(capogruppo.Id);
            await _dbContext.SaveChangesAsync();
            cmd.Ripristino = new TeamUndoSnapshot
            {
                Tipo = TipoAnnullamentoTeam.Crea,
                TeamId = team.Id,
                Dopo = new TeamStatoSnapshot { Id = team.Id, Nome = team.Nome, CapogruppoId = team.CapogruppoId.Value, Versione = team.Versione },
                MembriDopoId = new() { capogruppo.Id }
            };
            // La pubblicazione dell’Undo condivide l’ordine dei salvataggi protetti dal gate.
            dopoSalvataggio?.Invoke(cmd.Ripristino);
            return new EsitoTeamDTO { Id = team.Id, Nome = team.Nome };
        }

        public async Task<EsitoTeamDTO> Handle(ModificaTeamCommand cmd, Action<TeamUndoSnapshot> dopoSalvataggio = null)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var nome = ValidaNome(cmd.Nome);
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == cmd.TeamId && t.DataArchiviazione == null);
            if (team == null)
                throw new OperazioneNonConsentitaException("Il team selezionato non esiste più.");
            var capogruppo = team.Membri.SingleOrDefault(d => d.Id == cmd.CapogruppoId);
            if (capogruppo == null)
                throw new OperazioneNonConsentitaException("Il nuovo capogruppo deve appartenere al team.");
            VerificaContrattoCapogruppo(capogruppo);

            cmd.Ripristino = new TeamUndoSnapshot
            {
                Tipo = TipoAnnullamentoTeam.Modifica,
                TeamId = team.Id,
                Prima = new TeamStatoSnapshot { Id = team.Id, Nome = team.Nome, CapogruppoId = team.CapogruppoId.Value, Versione = team.Versione },
                MembriId = team.Membri.Select(m => m.Id).ToList()
            };
            team.Versione = Guid.NewGuid();
            team.Nome = nome;
            team.CapogruppoId = cmd.CapogruppoId;
            await _dbContext.SaveChangesAsync();
            cmd.Ripristino.Dopo = new TeamStatoSnapshot { Id = team.Id, Nome = team.Nome, CapogruppoId = team.CapogruppoId.Value, Versione = team.Versione };
            dopoSalvataggio?.Invoke(cmd.Ripristino);
            return new EsitoTeamDTO { Id = team.Id, Nome = team.Nome };
        }

        public async Task<string> Handle(EliminaTeamCommand cmd, Action<TeamUndoSnapshot> dopoSalvataggio = null)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == cmd.TeamId && t.DataArchiviazione == null);
            if (team == null)
                throw new OperazioneNonConsentitaException("Il team selezionato non esiste più.");

            return await ArchiviaTeam(_dbContext, team, cmd, dopoSalvataggio);
        }

        internal static async Task<string> ArchiviaTeam(PortPlannerDbContext db, Team team, EliminaTeamCommand cmd,
            Action<TeamUndoSnapshot> dopoSalvataggio, Action<TeamUndoSnapshot> completaModifiche = null,
            System.Collections.Generic.IEnumerable<ChiaveSlot> altriSlot = null, bool eliminaUltimoMembro = false)
        {
            var istante = cmd.Istante;
            var nome = team.Nome;
            var richieste = await db.Richieste
                .Where(r => r.TeamRichiedenteId == team.Id)
                .ToListAsync();
            var richiesteScaduteOra = richieste.Where(r => RichiesteTempo.DeveScadere(r, istante)).ToHashSet();
            if (!eliminaUltimoMembro && richieste.Any(r => RichiesteTempo.BloccaEliminazioneTeam(r, istante)))
                throw new OperazioneNonConsentitaException("Non è possibile eliminare il team mentre ha richieste future ancora modificabili.");

            var assegnazioni = await db.AssegnazioniTeam
                .Include(a => a.Persone)
                .Where(a => a.TeamId == team.Id)
                .ToListAsync();
            // Gli slot già iniziati restano nello storico per non alterare ore e straordinari.
            var assegnazioniFuture = assegnazioni
                .Where(a => RichiesteTempo.InizioSlot(a.Data, a.Slot) > istante)
                .ToList();
            var barcheGestite = await db.GestioniBarche
                .Where(g => g.TeamGestoreId == team.Id)
                .Select(g => g.BarcaId)
                .ToListAsync();
            var personeFuture = assegnazioniFuture.SelectMany(a => a.Persone).ToList();
            var personePerIdFuture = personeFuture.ToDictionary(p => p.Id);
            var idPersoneFuture = personePerIdFuture.Keys.ToHashSet();

            var richiesteCollegate = await db.Richieste
                .Where(r => r.TeamRichiedenteId == team.Id
                    || (r.AssegnazionePersonaId.HasValue && idPersoneFuture.Contains(r.AssegnazionePersonaId.Value)))
                .ToListAsync();
            var collegamenti = richieste.Where(r => r.AssegnazionePersonaId.HasValue)
                .Select(r => r.AssegnazionePersonaId.Value).Distinct().ToList();
            var collegamentiEsistenti = (await db.AssegnazioniPersone
                .Where(p => collegamenti.Contains(p.Id)).Select(p => p.Id).ToListAsync()).ToHashSet();
            // Un collegamento già pendente si conserva solo nello storico, anche dopo l'annullamento.
            foreach (var richiesta in richieste)
                if (richiesta.AssegnazionePersonaId is Guid id && !collegamentiEsistenti.Contains(id))
                    richiesta.ScollegaAssegnazione(null);

            var personeId = personeFuture.Select(p => p.DipendenteId).Distinct().ToList();
            var appartenenze = await db.Dipendenti.Where(d => personeId.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, d => d.TeamId == team.Id ? null : d.TeamId);
            var barcheSlotId = assegnazioniFuture.Select(a => a.BarcaId).Distinct().ToList();
            var blocchi = await db.SlotNonLavorativi
                .Where(b => barcheSlotId.Contains(b.BarcaId)).ToListAsync();

            var nuovaVersione = Guid.NewGuid();
            cmd.Ripristino = new TeamUndoSnapshot
            {
                Tipo = TipoAnnullamentoTeam.Elimina,
                TeamId = team.Id,
                Prima = new TeamStatoSnapshot { Id = team.Id, Nome = team.Nome, CapogruppoId = team.CapogruppoId.Value, Versione = team.Versione },
                Dopo = new TeamStatoSnapshot { Id = team.Id, Nome = team.Nome, CapogruppoId = team.CapogruppoId.Value, Versione = nuovaVersione },
                MembriId = team.Membri.Select(m => m.Id).ToList(),
                BarcheGestiteId = barcheGestite,
                Assegnazioni = assegnazioniFuture.Select(a => new TeamAssegnazioneSnapshot
                {
                    Id = a.Id,
                    BarcaId = a.BarcaId,
                    Data = a.Data,
                    Slot = a.Slot,
                    Origine = a.Origine,
                    NonLavorativo = blocchi.Any(b => b.BarcaId == a.BarcaId && b.Data == a.Data && b.Slot == a.Slot),
                    Persone = a.Persone.Select(p => new TeamPersonaAssegnataSnapshot
                    {
                        Id = p.Id,
                        DipendenteId = p.DipendenteId,
                        TeamDipendenteDopoId = appartenenze.TryGetValue(p.DipendenteId, out var teamDopoId) ? teamDopoId : null,
                        Ruolo = p.Ruolo,
                        NonSvolto = p.NonSvolto,
                        AssegnatoIl = p.AssegnatoIl
                    }).ToList()
                }).ToList(),
                Richieste = richiesteCollegate.Select(r =>
                {
                    personePerIdFuture.TryGetValue(r.AssegnazionePersonaId.GetValueOrDefault(), out var assegnazione);
                    return new TeamRichiestaSnapshot
                    {
                        Id = r.Id,
                        TeamRichiedenteId = r.TeamRichiedenteId,
                        TeamRichiedenteIdDopo = r.TeamRichiedenteId == team.Id ? null : r.TeamRichiedenteId,
                        TeamRichiedenteIdStorico = r.TeamRichiedenteId == team.Id && r.TeamRichiedenteIdStorico == Guid.Empty ? team.Id : r.TeamRichiedenteIdStorico,
                        TeamRichiedenteNomeStorico = r.TeamRichiedenteId == team.Id && string.IsNullOrWhiteSpace(r.TeamRichiedenteNomeStorico)
                            ? team.Nome : r.TeamRichiedenteNomeStorico,
                        AssegnazionePersonaId = r.AssegnazionePersonaId,
                        AssegnazionePersonaIdDopo = assegnazione == null ? r.AssegnazionePersonaId : null,
                        AssegnazionePersonaIdStorico = r.AssegnazionePersonaIdStorico ?? assegnazione?.Id,
                        AssegnazioneDipendenteIdStorico = r.AssegnazionePersonaIdStorico.HasValue
                            ? r.AssegnazioneDipendenteIdStorico : assegnazione?.DipendenteId,
                        Stato = richiesteScaduteOra.Contains(r) ? StatoRichiesta.Scaduta : r.Stato,
                        DipendenteId = r.DipendenteId.GetValueOrDefault(),
                        BarcaId = r.BarcaId,
                        Data = r.Data,
                        Slot = r.Slot,
                        Ruolo = r.Ruolo
                    };
                }).ToList()
            };

            await Richiesta.ScollegaDaAssegnazioni(db, personeFuture);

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
                else if (eliminaUltimoMembro && richiesta.Stato == StatoRichiesta.InAttesa)
                    richiesta.Stato = StatoRichiesta.Annullata;
            }

            foreach (var membro in team.Membri.ToList())
            {
                membro.TeamId = null;
                TeamMutationGate.Shared.RegistraAppartenenza(membro.Id);
            }

            var gestioni = await db.GestioniBarche
                .Where(g => g.TeamGestoreId == team.Id)
                .ToListAsync();
            foreach (var gestione in gestioni)
                gestione.TeamGestoreId = null;

            db.AssegnazioniPersone.RemoveRange(personeFuture);
            db.AssegnazioniTeam.RemoveRange(assegnazioniFuture);
            team.DataArchiviazione = istante;
            team.Versione = nuovaVersione;
            completaModifiche?.Invoke(cmd.Ripristino);
            var slotLiberati = cmd.Ripristino.Assegnazioni;
            await TeamMutationGate.Shared.SalvaSlot(slotLiberati.Select(a => a.Chiave)
                .Concat(altriSlot ?? Enumerable.Empty<ChiaveSlot>()), () => db.SaveChangesAsync());
            foreach (var slot in slotLiberati)
                slot.VersioneDopoEliminazione = TeamMutationGate.Shared.VersioneSlot(slot.BarcaId, slot.Data, slot.Slot);
            dopoSalvataggio?.Invoke(cmd.Ripristino);
            return nome;
        }

        private static string ValidaNome(string nome)
        {
            if (string.IsNullOrWhiteSpace(nome))
                throw new OperazioneNonConsentitaException("Il nome del team è obbligatorio.");

            return nome.Trim();
        }
    }
}
