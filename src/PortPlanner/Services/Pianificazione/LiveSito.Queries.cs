using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Pianificazione
{
    public record LiveSitoQuery(Guid SitoId, DateOnly Data, DateTimeOffset Istante, Guid? TeamCheConsulta = null);

    public record ProssimoSlotLiveDTO(DateOnly Data, Slot Slot, string Team);

    public record LiveSitoDTO(string Sito, Guid? BarcaId, string Barca, DateOnly Data, DateTimeOffset OraLocale,
        Slot Slot, bool NonLavorativo, TurnoDTO Turno, Guid? CapogruppoId, ProssimoSlotLiveDTO Prossimo);

    public partial class PianificazioneService
    {
        public async Task<LiveSitoDTO> Query(LiveSitoQuery qry)
        {
            var sito = await _dbContext.Siti.AsNoTracking().Where(s => s.Id == qry.SitoId)
                .Select(s => s.Nome).SingleOrDefaultAsync();
            if (sito == null)
                return null;

            var slot = Enum.GetValues<Slot>().Single(s =>
                RichiesteTempo.InizioSlot(qry.Data, s) <= qry.Istante && qry.Istante < RichiesteTempo.FineSlot(qry.Data, s));
            var oraLocale = TimeZoneInfo.ConvertTime(qry.Istante, RichiesteTempo.FusoOrario);
            var barca = await _dbContext.Barche.AsNoTracking()
                .Where(b => b.SitoId == qry.SitoId && b.Arrivo <= qry.Data && qry.Data <= b.Partenza)
                .Select(b => new { b.Id, b.Nome, b.Partenza })
                .SingleOrDefaultAsync();
            if (barca == null)
                return new(sito, null, null, qry.Data, oraLocale, slot, false, null, null, null);

            var nonLavorativo = await _dbContext.SlotNonLavorativi
                .AnyAsync(s => s.BarcaId == barca.Id && s.Data == qry.Data && s.Slot == slot);
            var assegnazioni = _dbContext.AssegnazioniTeam.AsNoTracking().Where(a => a.BarcaId == barca.Id);
            var attuale = await ConPersoneDelTurno(assegnazioni.Where(a => a.Data == qry.Data && a.Slot == slot))
                .Include(a => a.Team).ThenInclude(t => t.Capogruppo).ThenInclude(d => d.Utente)
                .Include(a => a.Team).ThenInclude(t => t.Membri).ThenInclude(d => d.Utente)
                .Include(a => a.Team).ThenInclude(t => t.Membri).ThenInclude(d => d.Patenti)
                .SingleOrDefaultAsync();
            if (attuale != null)
            {
                var team = DettaglioTeam(attuale.Team, qry.Data, qry.TeamCheConsulta);
                team.Capogruppo = attuale.Team.Capogruppo?.Utente.NomeCompleto ?? attuale.Team.CapogruppoStorico;
                var turno = DettaglioTurno(attuale, team, await Vincoli(qry.Data, qry.Data, attuale.Id),
                    teamCheConsulta: qry.TeamCheConsulta);
                return new(sito, barca.Id, barca.Nome, qry.Data, oraLocale, slot, nonLavorativo,
                    turno, attuale.Team.CapogruppoId, null);
            }

            var prossimo = await assegnazioni
                .Where(a => a.Data <= barca.Partenza &&
                    (a.Data > qry.Data || (a.Data == qry.Data && a.Slot > slot)))
                .OrderBy(a => a.Data).ThenBy(a => a.Slot)
                .Select(a => new ProssimoSlotLiveDTO(a.Data, a.Slot, a.Team.Nome))
                .FirstOrDefaultAsync();
            return new(sito, barca.Id, barca.Nome, qry.Data, oraLocale, slot, nonLavorativo, null, null, prossimo);
        }
    }
}
