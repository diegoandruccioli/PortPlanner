using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Turni
{
    public enum StatoTurnoRiepilogo { Svolto, InCorso, Previsto, NonSvolto }

    public record TurniRiepilogoOreQuery(Guid DipendenteId, DateOnly Dal, DateOnly Al, DateTimeOffset Istante);

    public record TurnoRiepilogoOreDTO(DateOnly Data, Slot Slot, string Barca, string Sito, Ruolo Ruolo, StatoTurnoRiepilogo Stato,
        Guid AssegnazionePersonaId = default, bool Segnabile = false)
    {
        public int Ore => Stato == StatoTurnoRiepilogo.NonSvolto ? 0 : SlotExtensions.OreDiUnoSlot;
    }

    public partial class TurniService
    {
        public async Task<IReadOnlyList<TurnoRiepilogoOreDTO>> Query(TurniRiepilogoOreQuery qry)
        {
            var turni = await RiepilogoOre(new[] { qry.DipendenteId }, qry.Dal, qry.Al, qry.Istante);
            return turni[qry.DipendenteId].ToArray();
        }

        internal async Task<ILookup<Guid, TurnoRiepilogoOreDTO>> RiepilogoOre(
            IReadOnlyCollection<Guid> dipendenti, DateOnly dal, DateOnly al, DateTimeOffset istante)
        {
            var turni = await _dbContext.AssegnazioniPersone.AsNoTracking()
                .Where(p => dipendenti.Contains(p.DipendenteId) && p.AssegnazioneTeam.Data >= dal && p.AssegnazioneTeam.Data <= al)
                .OrderBy(p => p.AssegnazioneTeam.Data).ThenBy(p => p.AssegnazioneTeam.Slot).ThenBy(p => p.Id)
                .Select(p => new
                {
                    p.Id, p.DipendenteId, p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot, p.Ruolo, p.NonSvolto,
                    Barca = p.AssegnazioneTeam.Barca.Nome, Sito = p.AssegnazioneTeam.Barca.Sito.Nome
                }).ToListAsync();
            return turni.ToLookup(t => t.DipendenteId, t => new TurnoRiepilogoOreDTO(t.Data, t.Slot, t.Barca, t.Sito, t.Ruolo,
                StatoTurno(t.Data, t.Slot, t.NonSvolto, istante), t.Id, Segnabile(t.Data, t.Slot, t.NonSvolto, istante)));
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
