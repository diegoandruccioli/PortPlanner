using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Services.Turni
{
    public enum StatoTurnoRiepilogo { Svolto, InCorso, Previsto, NonSvolto }

    public record TurniRiepilogoOreQuery(Guid DipendenteId, DateOnly Dal, DateOnly Al, DateTimeOffset Istante);

    public record TurnoRiepilogoOreDTO(DateOnly Data, Slot Slot, string Barca, string Sito, Ruolo Ruolo, StatoTurnoRiepilogo Stato)
    {
        public int Ore => Stato == StatoTurnoRiepilogo.NonSvolto ? 0 : SlotExtensions.OreDiUnoSlot;
    }

    public partial class TurniService
    {
        public async Task<IReadOnlyList<TurnoRiepilogoOreDTO>> Query(TurniRiepilogoOreQuery qry)
        {
            var turni = await _dbContext.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.DipendenteId == qry.DipendenteId && p.AssegnazioneTeam.Data >= qry.Dal && p.AssegnazioneTeam.Data <= qry.Al)
                .OrderBy(p => p.AssegnazioneTeam.Data).ThenBy(p => p.AssegnazioneTeam.Slot).ThenBy(p => p.Id)
                .Select(p => new
                {
                    p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot, p.Ruolo, p.NonSvolto,
                    Barca = p.AssegnazioneTeam.Barca.Nome, Sito = p.AssegnazioneTeam.Barca.Sito.Nome
                }).ToListAsync();
            return turni.Select(t => new TurnoRiepilogoOreDTO(t.Data, t.Slot, t.Barca, t.Sito, t.Ruolo,
                StatoTurno(t.Data, t.Slot, t.NonSvolto, qry.Istante))).ToArray();
        }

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
