using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Validazione
{
    public class ViciniAlLimiteStraordinariQuery
    {
        public int Anno { get; set; }
    }

    public partial class ValidazioneService
    {
        public async Task<HashSet<Guid>> Query(ViciniAlLimiteStraordinariQuery qry)
        {
            var ids = await _dbContext.Dipendenti.AsNoTracking()
                .Where(d => d.TipoContratto == TipoContratto.AContratto)
                .Select(d => d.Id).ToListAsync();
            var contratti = await Contratti(_dbContext, ids);
            var turni = await TurniAssegnati(_dbContext, ids);
            return contratti.Where(c => RiepilogoOreDTO.SuperaSoglia(
                    RegoleContrattuali.StraordinariNellAnno(c.Value, turni.GetValueOrDefault(c.Key) ?? new(), qry.Anno),
                    RegoleContrattuali.LimiteStraordinari(c.Value.OreSettimanali.Value)))
                .Select(c => c.Key).ToHashSet();
        }
    }
}
