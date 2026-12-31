using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Avvisi
{
    public class SegnaAvvisoLettoCommand
    {
        public Guid AvvisoId { get; set; }
        public Guid CapogruppoId { get; set; }
    }

    public class SegnaTuttiAvvisiLettiCommand
    {
        public Guid CapogruppoId { get; set; }
    }

    public class RipristinaAvvisiNonLettiCommand
    {
        public Guid CapogruppoId { get; set; }
        public IReadOnlyCollection<Guid> AvvisoIds { get; set; }
    }

    public partial class AvvisiService
    {
        public async Task Handle(SegnaAvvisoLettoCommand cmd)
        {
            var avviso = await _dbContext.Avvisi
                .SingleOrDefaultAsync(a => a.Id == cmd.AvvisoId && a.CapogruppoId == cmd.CapogruppoId)
                ?? throw new OperazioneNonConsentitaException("L'avviso non esiste più.");
            avviso.Letto = true;
            await _dbContext.SaveChangesAsync();
        }

        public async Task Handle(RipristinaAvvisiNonLettiCommand cmd)
        {
            if (cmd.AvvisoIds == null || cmd.AvvisoIds.Count == 0)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            var distinctIds = cmd.AvvisoIds.Distinct().ToList();
            var avvisi = await _dbContext.Avvisi
                .Where(a => a.CapogruppoId == cmd.CapogruppoId && distinctIds.Contains(a.Id))
                .ToListAsync();
            var esistonoAltriNonLetti = await _dbContext.Avvisi
                .AnyAsync(a => a.CapogruppoId == cmd.CapogruppoId && a.Letto == false);
            if (avvisi.Count != distinctIds.Count || avvisi.Any(a => !a.Letto) || esistonoAltriNonLetti)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            foreach (var avviso in avvisi)
                avviso.Letto = false;
            await _dbContext.SaveChangesAsync();
        }

        public async Task<List<Guid>> Handle(SegnaTuttiAvvisiLettiCommand cmd)
        {
            var avvisi = await _dbContext.Avvisi
                .Where(a => a.CapogruppoId == cmd.CapogruppoId && a.Letto == false)
                .ToListAsync();
            foreach (var avviso in avvisi)
                avviso.Letto = true;
            await _dbContext.SaveChangesAsync();
            return avvisi.Select(a => a.Id).ToList();
        }
    }
}
