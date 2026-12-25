using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Pianificazione
{
    public class LiveSitoQuery
    {
        public Guid SitoId { get; set; }
        public DateOnly Data { get; set; }
        public DateTimeOffset Istante { get; set; }
        public Guid? TeamCheConsulta { get; set; }
    }

    public class ProssimoSlotLiveDTO
    {
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public string Team { get; set; }
    }

    public class LiveSitoDTO
    {
        public string Sito { get; set; }
        public Guid? BarcaId { get; set; }
        public string Barca { get; set; }
        public DateOnly Data { get; set; }
        public DateTimeOffset OraLocale { get; set; }
        public Slot Slot { get; set; }
        public bool NonLavorativo { get; set; }
        public TurnoDTO Turno { get; set; }
        public Guid? CapogruppoId { get; set; }
        public ProssimoSlotLiveDTO Prossimo { get; set; }
    }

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
                return new LiveSitoDTO
                {
                    Sito = sito,
                    Data = qry.Data,
                    OraLocale = oraLocale,
                    Slot = slot,
                    NonLavorativo = false
                };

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
                return new LiveSitoDTO
                {
                    Sito = sito,
                    BarcaId = barca.Id,
                    Barca = barca.Nome,
                    Data = qry.Data,
                    OraLocale = oraLocale,
                    Slot = slot,
                    NonLavorativo = nonLavorativo,
                    Turno = turno,
                    CapogruppoId = attuale.Team.CapogruppoId
                };
            }

            var prossimo = await assegnazioni
                .Where(a => a.Data <= barca.Partenza &&
                    (a.Data > qry.Data || (a.Data == qry.Data && a.Slot > slot)))
                .OrderBy(a => a.Data).ThenBy(a => a.Slot)
                .Select(a => new ProssimoSlotLiveDTO { Data = a.Data, Slot = a.Slot, Team = a.Team.Nome })
                .FirstOrDefaultAsync();
            return new LiveSitoDTO
            {
                Sito = sito,
                BarcaId = barca.Id,
                Barca = barca.Nome,
                Data = qry.Data,
                OraLocale = oraLocale,
                Slot = slot,
                NonLavorativo = nonLavorativo,
                Prossimo = prossimo
            };
        }
    }
}
