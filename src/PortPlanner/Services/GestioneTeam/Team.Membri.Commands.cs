using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.GestioneTeam
{
    public class ModificaAppartenenzaTeamCommand
    {
        public Guid DipendenteId { get; set; }
        public Guid? ProvenienzaId { get; set; }
        public Guid? DestinazioneId { get; set; }
        public Guid? NuovoCapogruppoId { get; set; }
        public Ruolo? RuoloSezione { get; set; }
        public Guid? VersioneProvenienza { get; set; }
        public Guid? VersioneDestinazione { get; set; }
        public bool Confermata { get; set; }
        public DateTimeOffset? Istante { get; set; }
        public string Mittente { get; set; }
    }

    public class EsitoAppartenenzaTeamDTO
    {
        public Guid? TeamSelezionatoId { get; set; }
        public string Messaggio { get; set; }
    }

    public partial class TeamService
    {
        public async Task<EsitoAppartenenzaTeamDTO> Handle(ModificaAppartenenzaTeamCommand cmd,
            Action<TeamUndoSnapshot> dopoSalvataggio = null)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            if (cmd.ProvenienzaId == cmd.DestinazioneId)
                throw new OperazioneNonConsentitaException("Indica un team diverso da quello di appartenenza.");

            var persona = await _dbContext.Dipendenti.Include(d => d.Utente)
                .SingleOrDefaultAsync(d => d.Id == cmd.DipendenteId);
            if (persona == null || persona.TeamId != cmd.ProvenienzaId
                || !await _dbContext.Dipendenti.AnyAsync(d => d.Id == cmd.DipendenteId && d.TeamId == cmd.ProvenienzaId))
                throw new OperazioneNonConsentitaException("Il lavoratore non esiste o ha cambiato team. Ricarica la pagina.");
            if (cmd.RuoloSezione.HasValue && persona.RuoloPrincipale != cmd.RuoloSezione)
                throw new OperazioneNonConsentitaException("Il ruolo principale del lavoratore non corrisponde alla sezione.");
            if (cmd.ProvenienzaId.HasValue && !cmd.Confermata)
                throw new OperazioneNonConsentitaException("Conferma l'operazione sul membro del team.");

            var provenienza = await CaricaTeamAttivo(cmd.ProvenienzaId, cmd.VersioneProvenienza);
            var destinazione = await CaricaTeamAttivo(cmd.DestinazioneId, cmd.VersioneDestinazione);
            var archivia = provenienza?.Membri.Count == 1;
            Dipendente sostituto = null;
            if (!archivia && provenienza?.CapogruppoId == persona.Id)
            {
                sostituto = provenienza.Membri.SingleOrDefault(m => m.Id != persona.Id && m.Id == cmd.NuovoCapogruppoId);
                if (sostituto == null)
                    throw new OperazioneNonConsentitaException("Scegli un nuovo capogruppo fra i membri a contratto che rimangono nel team.");
                VerificaContrattoCapogruppo(sostituto);
            }
            else if (cmd.NuovoCapogruppoId.HasValue)
                throw new OperazioneNonConsentitaException("La sostituzione del capogruppo non è prevista per questa operazione.");

            var nome = persona.Utente.NomeCompleto;
            var istante = cmd.Istante
                ?? throw new OperazioneNonConsentitaException("L'istante dell'operazione non è stato specificato.");
            var avvisi = new List<Avviso>();
            if (provenienza != null && !archivia)
                avvisi.Add(AvvisoMembro(sostituto?.Id ?? provenienza.CapogruppoId.Value,
                    destinazione == null ? TipoAvvisoInformativo.MembroRimossoDalTeam : TipoAvvisoInformativo.MembroSpostatoNelTeam,
                    destinazione == null ? "Membro rimosso dal team" : "Membro spostato dal team",
                    destinazione == null ? $"{nome} è stato rimosso da {provenienza.Nome}."
                        : $"{nome} è stato spostato da {provenienza.Nome} a {destinazione.Nome}.", istante, cmd.Mittente));
            if (destinazione != null)
                avvisi.Add(AvvisoMembro(destinazione.CapogruppoId.Value,
                    provenienza == null ? TipoAvvisoInformativo.MembroAggiuntoAlTeam : TipoAvvisoInformativo.MembroSpostatoNelTeam,
                    provenienza == null ? "Membro aggiunto al team" : "Membro spostato nel team",
                    provenienza == null ? $"{nome} è stato aggiunto a {destinazione.Nome}."
                        : $"{nome} è stato spostato da {provenienza.Nome} a {destinazione.Nome}.", istante, cmd.Mittente));

            void Completa(TeamUndoSnapshot snapshot)
            {
                snapshot.DipendenteSpostatoId = persona.Id;
                snapshot.VersioneAppartenenza = TeamMutationGate.Shared.RegistraAppartenenza(persona.Id);
                if (destinazione != null)
                    destinazione.Versione = Guid.NewGuid();
                snapshot.DestinazioneDopo = StatoTeam(destinazione);
                persona.TeamId = destinazione?.Id;
                persona.Team = destinazione;
                _dbContext.Avvisi.AddRange(avvisi);
                snapshot.AvvisiId = avvisi.Select(a => a.Id).ToList();
            }

            if (archivia)
            {
                await ArchiviaTeam(_dbContext, provenienza, new EliminaTeamCommand { TeamId = provenienza.Id, Istante = istante },
                    dopoSalvataggio, snapshot =>
                    {
                        Completa(snapshot);
                        foreach (var assegnato in snapshot.Assegnazioni.SelectMany(a => a.Persone)
                            .Where(p => p.DipendenteId == persona.Id))
                            assegnato.TeamDipendenteDopoId = destinazione?.Id;
                    });
                return new EsitoAppartenenzaTeamDTO
                {
                    TeamSelezionatoId = destinazione?.Id,
                    Messaggio = $"{provenienza.Nome} eliminato"
                };
            }

            var undo = new TeamUndoSnapshot
            {
                Tipo = TipoAnnullamentoTeam.Appartenenza,
                TeamId = provenienza?.Id ?? destinazione.Id,
                Prima = StatoTeam(provenienza)
            };
            if (provenienza != null)
            {
                provenienza.Versione = Guid.NewGuid();
                if (sostituto != null)
                    provenienza.CapogruppoId = sostituto.Id;
            }
            undo.Dopo = StatoTeam(provenienza);
            var messaggio = destinazione == null ? $"{nome} rimosso dal team"
                : provenienza == null ? $"{nome} aggiunto a {destinazione.Nome}"
                : $"{nome} spostato in {destinazione.Nome}";
            if (sostituto != null)
            {
                await _dbContext.Entry(sostituto).Reference(d => d.Utente).LoadAsync();
                messaggio += $". Capogruppo di {provenienza.Nome}: {sostituto.Utente.NomeCompleto}";
            }
            Completa(undo);
            await _dbContext.SaveChangesAsync();
            dopoSalvataggio?.Invoke(undo);
            return new EsitoAppartenenzaTeamDTO
            {
                TeamSelezionatoId = destinazione?.Id ?? provenienza.Id,
                Messaggio = messaggio
            };
        }

        private async Task<Team> CaricaTeamAttivo(Guid? id, Guid? versione)
        {
            if (!id.HasValue)
                return null;
            var team = await _dbContext.Team.Include(t => t.Membri)
                .SingleOrDefaultAsync(t => t.Id == id && t.DataArchiviazione == null);
            if (team == null || (versione.HasValue && team.Versione != versione)
                || !await VersioneCorrente(StatoTeam(team)))
                throw new OperazioneNonConsentitaException("Uno dei team è cambiato o non è più attivo. Ricarica la pagina.");
            if (!team.Membri.Any(m => m.Id == team.CapogruppoId))
                throw new OperazioneNonConsentitaException("Il team non ha un capogruppo tra i suoi membri.");
            return team;
        }

        private static void VerificaContrattoCapogruppo(Dipendente candidato)
        {
            if (candidato.TipoContratto != TipoContratto.AContratto)
                throw new OperazioneNonConsentitaException("Un lavoratore a chiamata non può diventare capogruppo.");
        }

        private static TeamStatoSnapshot StatoTeam(Team team) => team == null ? null : new()
        {
            Id = team.Id, Versione = team.Versione, Nome = team.Nome, CapogruppoId = team.CapogruppoId.Value
        };

        private static Avviso AvvisoMembro(Guid destinatario, TipoAvvisoInformativo tipo, string titolo,
            string dettaglio, DateTimeOffset istante, string mittente) => AvvisiService.Prepara(new CreaAvvisoCommand
        {
            CapogruppoId = destinatario, Tipo = tipo, Titolo = titolo,
            Dettaglio = dettaglio.Length <= 500 ? dettaglio : dettaglio[..499] + "…",
            Mittente = mittente, Link = "/Capogruppo", Data = istante
        });
    }
}
