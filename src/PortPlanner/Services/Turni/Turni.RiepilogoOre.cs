using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Turni
{
    public enum StatoTurnoRiepilogo { Svolto, InCorso, Previsto, NonSvolto }

    public class TurniRiepilogoOreQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class TurnoRiepilogoOreDTO
    {
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public string Barca { get; set; }
        public string Sito { get; set; }
        public Ruolo Ruolo { get; set; }
        public StatoTurnoRiepilogo Stato { get; set; }
        public Guid AssegnazionePersonaId { get; set; }
        public bool Segnabile { get; set; }

        public int Ore => Stato == StatoTurnoRiepilogo.NonSvolto ? 0 : SlotExtensions.OreDiUnoSlot;
    }

    public partial class TurniService
    {
        public async Task<IReadOnlyList<TurnoRiepilogoOreDTO>> Query(TurniRiepilogoOreQuery qry)
        {
            var turni = await RiepilogoOre(_dbContext, new[] { qry.DipendenteId }, qry.Dal, qry.Al, qry.Istante);
            return turni[qry.DipendenteId].ToArray();
        }

        internal static async Task<ILookup<Guid, TurnoRiepilogoOreDTO>> RiepilogoOre(
            PortPlannerDbContext db, IReadOnlyCollection<Guid> dipendenti, DateOnly dal, DateOnly al, DateTimeOffset istante)
        {
            var turni = await db.AssegnazioniPersone.AsNoTracking()
                .Where(p => dipendenti.Contains(p.DipendenteId) && p.AssegnazioneTeam.Data >= dal && p.AssegnazioneTeam.Data <= al)
                .OrderBy(p => p.AssegnazioneTeam.Data).ThenBy(p => p.AssegnazioneTeam.Slot).ThenBy(p => p.Id)
                .Select(p => new
                {
                    p.Id, p.DipendenteId, p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot, p.Ruolo, p.NonSvolto,
                    Barca = p.AssegnazioneTeam.Barca.Nome, Sito = p.AssegnazioneTeam.Barca.Sito.Nome
                }).ToListAsync();
            return turni.ToLookup(t => t.DipendenteId, t => new TurnoRiepilogoOreDTO
            {
                Data = t.Data,
                Slot = t.Slot,
                Barca = t.Barca,
                Sito = t.Sito,
                Ruolo = t.Ruolo,
                Stato = StatoTurno(t.Data, t.Slot, t.NonSvolto, istante),
                AssegnazionePersonaId = t.Id,
                Segnabile = Segnabile(t.Data, t.Slot, t.NonSvolto, istante)
            });
        }

        // Il supervisore può segnare non svolto un turno già iniziato, non uno ancora previsto.
        private static bool Segnabile(DateOnly data, Slot slot, bool nonSvolto, DateTimeOffset istante) =>
            !nonSvolto && RichiesteTempo.InizioSlot(data, slot) <= istante;

        private static StatoTurnoRiepilogo StatoTurno(DateOnly data, Slot slot, bool nonSvolto, DateTimeOffset istante)
        {
            if (nonSvolto)
                return StatoTurnoRiepilogo.NonSvolto;
            if (RichiesteTempo.FineSlot(data, slot) <= istante)
                return StatoTurnoRiepilogo.Svolto;
            return RichiesteTempo.InizioSlot(data, slot) <= istante ? StatoTurnoRiepilogo.InCorso : StatoTurnoRiepilogo.Previsto;
        }
    }
}
