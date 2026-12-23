using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Services.GestioneTeam
{
    internal readonly record struct ChiaveSlot(Guid BarcaId, DateOnly Data, Slot Slot);

    public sealed partial class TeamMutationGate
    {
        internal Task SalvaSlot(PortPlannerDbContext db, ChiaveSlot slot) =>
            SalvaSlot(db, new[] { slot }, () => db.SaveChangesAsync());

        // Chi chiama detiene il gate per il confronto, il salvataggio e l'aggiornamento delle versioni.
        internal async Task SalvaSlot(PortPlannerDbContext db, IEnumerable<ChiaveSlot> slot, Func<Task> salva)
        {
            var chiavi = slot.Distinct().ToArray();
            if (chiavi.Length == 0)
            {
                await salva();
                return;
            }

            var logger = db.GetService<ILoggerFactory>().CreateLogger<TeamMutationGate>();
            var opzioni = (DbContextOptions<PortPlannerDbContext>)db.GetService<IDbContextOptions>();
            Dictionary<ChiaveSlot, StatoSlot> prima;
            try
            {
                // Il tracker fornisce solo le chiavi dei nuovi turni, per trovare eventuali righe persona rimaste orfane.
                var nuoviTurni = db.ChangeTracker.Entries<AssegnazioneTeam>()
                    .Where(e => e.State == EntityState.Added)
                    .ToLookup(e => new ChiaveSlot(e.Entity.BarcaId, e.Entity.Data, e.Entity.Slot), e => e.Entity.Id);
                await using var lettura = new PortPlannerDbContext(opzioni);
                prima = new Dictionary<ChiaveSlot, StatoSlot>();
                foreach (var chiave in chiavi)
                    prima.Add(chiave, await LeggiSlot(lettura, chiave, nuoviTurni[chiave]));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Stato iniziale indeterminato per {NumeroSlot} slot.", chiavi.Length);
                prima = null;
            }

            var mutate = chiavi;
            try
            {
                await salva();
            }
            finally
            {
                if (prima != null)
                {
                    try
                    {
                        await using var lettura = new PortPlannerDbContext(opzioni);
                        var diverse = new List<ChiaveSlot>();
                        foreach (var (chiave, stato) in prima)
                        {
                            var dopo = await LeggiSlot(lettura, chiave, stato.IdTurniDaVerificare);
                            if (!stato.CoincideCon(dopo))
                                diverse.Add(chiave);
                        }
                        mutate = diverse.ToArray();
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Esito indeterminato dopo il salvataggio di {NumeroSlot} slot.", chiavi.Length);
                    }
                }

                foreach (var chiave in mutate)
                    RegistraMutazioneSlot(chiave);
            }
        }

        private static async Task<StatoSlot> LeggiSlot(
            PortPlannerDbContext db, ChiaveSlot chiave, IEnumerable<Guid> idTurniDaVerificare)
        {
            var turni = await db.AssegnazioniTeam.AsNoTracking()
                .Where(a => a.BarcaId == chiave.BarcaId && a.Data == chiave.Data && a.Slot == chiave.Slot)
                .OrderBy(a => a.Id)
                .Select(a => new RigaTurno { Id = a.Id, TeamId = a.TeamId, Origine = a.Origine })
                .ToArrayAsync();
            var idTurni = idTurniDaVerificare.Concat(turni.Select(a => a.Id)).Distinct().ToArray();
            var persone = await db.AssegnazioniPersone.AsNoTracking()
                .Where(p => idTurni.Contains(p.AssegnazioneTeamId))
                .OrderBy(p => p.Id)
                .Select(p => new RigaPersona
                {
                    Id = p.Id,
                    AssegnazioneTeamId = p.AssegnazioneTeamId,
                    DipendenteId = p.DipendenteId,
                    Ruolo = p.Ruolo,
                    NonSvolto = p.NonSvolto
                })
                .ToArrayAsync();
            var bloccato = await db.SlotNonLavorativi.AsNoTracking()
                .AnyAsync(s => s.BarcaId == chiave.BarcaId && s.Data == chiave.Data && s.Slot == chiave.Slot);
            var teamGestoreId = await db.GestioniBarche.AsNoTracking()
                .Where(g => g.BarcaId == chiave.BarcaId).Select(g => g.TeamGestoreId).SingleOrDefaultAsync();
            return new StatoSlot
            {
                Turni = turni,
                Persone = persone,
                Bloccato = bloccato,
                TeamGestoreId = teamGestoreId,
                IdTurniDaVerificare = idTurni
            };
        }

        private sealed class RigaTurno
        {
            public Guid Id { get; set; }
            public Guid TeamId { get; set; }
            public OrigineAssegnazione Origine { get; set; }
        }

        private sealed class RigaPersona
        {
            public Guid Id { get; set; }
            public Guid AssegnazioneTeamId { get; set; }
            public Guid DipendenteId { get; set; }
            public Ruolo Ruolo { get; set; }
            public bool NonSvolto { get; set; }
        }

        private sealed class StatoSlot
        {
            public RigaTurno[] Turni { get; set; }
            public RigaPersona[] Persone { get; set; }
            public bool Bloccato { get; set; }
            public Guid? TeamGestoreId { get; set; }
            public Guid[] IdTurniDaVerificare { get; set; }

            public bool CoincideCon(StatoSlot altro) =>
                Bloccato == altro.Bloccato && TeamGestoreId == altro.TeamGestoreId
                && Turni.Select(t => (t.Id, t.TeamId, t.Origine))
                    .SequenceEqual(altro.Turni.Select(t => (t.Id, t.TeamId, t.Origine)))
                && Persone.Select(p => (p.Id, p.AssegnazioneTeamId, p.DipendenteId, p.Ruolo, p.NonSvolto))
                    .SequenceEqual(altro.Persone.Select(p => (p.Id, p.AssegnazioneTeamId, p.DipendenteId, p.Ruolo, p.NonSvolto)));
        }
    }
}
