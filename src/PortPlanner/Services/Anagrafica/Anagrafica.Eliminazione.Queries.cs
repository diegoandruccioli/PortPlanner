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
using PortPlanner.Services.Pianificazione;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Anagrafica
{
    public class AnteprimaEliminazioneQuery
    {
        public Guid Id { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class CandidatoCapogruppoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
    }

    public class AnteprimaEliminazioneDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public string Team { get; set; }
        public int TurniFuturi { get; set; }
        public int RichiestePendenti { get; set; }
        public int TurniPassati { get; set; }
        public bool ArchiviaTeam { get; set; }
        public bool RichiedeSostituto { get; set; }
        public IReadOnlyList<CandidatoCapogruppoDTO> Candidati { get; set; }
        public string Versione { get; set; }
    }

    public partial class AnagraficaService
    {
        public async Task<AnteprimaEliminazioneDTO> Query(AnteprimaEliminazioneQuery qry)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            return (await LeggiEliminazione(qry.Id, qry.Istante)).Anteprima;
        }

        private async Task<(AnteprimaEliminazioneDTO Anteprima, Dipendente Dipendente, Team Team,
            List<Team> Riferimenti, List<AssegnazionePersona> Persone, List<Richiesta> Richieste)>
            LeggiEliminazione(Guid id, DateTimeOffset istante)
        {
            var d = await CaricaLavoratore(id, true);
            if (d == null)
                return default;

            var riferimenti = await _dbContext.Team.Include(t => t.Membri).ThenInclude(m => m.Utente)
                .Where(t => t.CapogruppoId == id || t.Id == d.TeamId).OrderBy(t => t.Id).ToListAsync();
            var team = riferimenti.SingleOrDefault(t => t.Id == d.TeamId && t.DataArchiviazione == null);
            var isCapogruppo = team?.CapogruppoId == id;
            var archivia = isCapogruppo && team.Membri.Count == 1;
            var richieste = await Richiesta.RichiesteDelLavoratore(_dbContext, id, d.UtenteId).OrderBy(r => r.Id).ToListAsync();
            var turniTeam = archivia
                ? (await _dbContext.AssegnazioniTeam.Where(a => a.TeamId == team.Id).ToListAsync())
                    .Where(a => RichiesteTempo.InizioSlot(a.Data, a.Slot) > istante).OrderBy(a => a.Id).ToList()
                : new List<AssegnazioneTeam>();
            var turniTeamId = turniTeam.Select(a => a.Id).ToArray();
            var persone = await _dbContext.AssegnazioniPersone.Include(p => p.AssegnazioneTeam)
                .Where(p => p.DipendenteId == id || turniTeamId.Contains(p.AssegnazioneTeamId)).OrderBy(p => p.Id).ToListAsync();
            var personeId = persone.Select(p => p.Id).ToArray();
            var effettiRichieste = await _dbContext.Richieste.Where(r =>
                (r.AssegnazionePersonaId.HasValue && personeId.Contains(r.AssegnazionePersonaId.Value)) ||
                (archivia && r.TeamRichiedenteId == d.TeamId)).OrderBy(r => r.Id).ToListAsync();
            var futuri = persone.Where(p => RichiesteTempo.FineSlot(p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot) > istante)
                .Select(p => p.AssegnazioneTeamId).Concat(turniTeamId).Distinct().Count();
            var pendenti = richieste.Where(r => Richiesta.DaAnnullarePerEliminazione(r, id, d.UtenteId))
                .Concat(effettiRichieste.Where(r => archivia && r.TeamRichiedenteId == d.TeamId &&
                    r.Stato == StatoRichiesta.InAttesa && !RichiesteTempo.DeveScadere(r, istante))).Select(r => r.Id).Distinct().Count();
            var passati = persone.Count(p => p.DipendenteId == id &&
                RichiesteTempo.FineSlot(p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot) <= istante);
            var candidati = isCapogruppo ? team.Membri.Where(m => m.Id != id && m.TipoContratto == TipoContratto.AContratto)
                .OrderBy(m => m.Utente.Cognome).ThenBy(m => m.Id)
                .Select(m => new CandidatoCapogruppoDTO { Id = m.Id, Nome = m.Utente.NomeCompleto }).ToArray()
                : Array.Empty<CandidatoCapogruppoDTO>();
            var versione = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                Dati = LeggiDati(d).Versione, d.TeamId, Appartenenza = TeamMutationGate.Shared.VersioneAppartenenza(id),
                Team = riferimenti.Select(t => new { t.Id, t.Versione, t.CapogruppoId, t.Nome,
                    Membri = t.Membri.OrderBy(m => m.Id).Select(m => new { m.Id, m.TipoContratto }) }),
                Persone = persone.Select(p => new { p.Id, p.AssegnazioneTeamId, p.DipendenteId, p.Ruolo, p.NonSvolto,
                    p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot, p.AssegnazioneTeam.BarcaId }),
                TurniTeam = turniTeamId,
                Richieste = richieste.Concat(effettiRichieste).DistinctBy(r => r.Id)
                    .Select(r => new { r.Id, r.Stato, r.AssegnazionePersonaId, r.DipendenteId, r.TeamRichiedenteId,
                        r.RichiedenteId, r.DestinatarioId, r.DecisoreId, r.Data, r.Slot, r.BarcaId, r.Ruolo }),
                futuri, pendenti, passati, candidati
            })));
            return (new AnteprimaEliminazioneDTO
            {
                Id = id,
                Nome = d.Utente.NomeCompleto,
                Team = team?.Nome,
                TurniFuturi = futuri,
                RichiestePendenti = pendenti,
                TurniPassati = passati,
                ArchiviaTeam = archivia,
                RichiedeSostituto = isCapogruppo && !archivia,
                Candidati = candidati,
                Versione = versione
            }, d, team, riferimenti, persone, richieste);
        }
    }
}
