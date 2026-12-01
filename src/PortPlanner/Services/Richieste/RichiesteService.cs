using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;

namespace PortPlanner.Services.Richieste
{
    public class CreaRichiestaCommand
    {
        public Guid DipendenteId { get; set; }
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Ruolo Ruolo { get; set; }
        public Guid TeamRichiedenteId { get; set; }
        public Guid RichiedenteId { get; set; }
    }

    public class RichiestaDTO
    {
        public Guid Id { get; set; }
        public StatoRichiesta Stato { get; set; }
        public Guid? TeamDestinatarioId { get; set; }
        public bool AvvisoRichiestaAltroTeam { get; set; }
    }

    public class RichiesteService
    {
        private readonly PortPlannerDbContext _dbContext;

        public RichiesteService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<RichiestaDTO> CreaAsync(CreaRichiestaCommand command)
        {
            if (!Enum.IsDefined(command.Slot))
                throw new ArgumentOutOfRangeException(nameof(command), "Lo slot non è valido.");
            if (!Enum.IsDefined(command.Ruolo))
                throw new ArgumentOutOfRangeException(nameof(command), "Il ruolo non è valido.");

            var adesso = DateTime.Now;
            await ScadiAsync(adesso);
            var dipendente = await _dbContext.Dipendenti.SingleAsync(d => d.Id == command.DipendenteId);
            if (dipendente.TeamId == command.TeamRichiedenteId)
                throw new InvalidOperationException("Non si può richiedere una persona del proprio team.");

            var inizioSlot = InizioSlot(command.Data, command.Slot);
            var richiesta = new Richiesta
            {
                DipendenteId = command.DipendenteId,
                BarcaId = command.BarcaId,
                Data = command.Data,
                Slot = command.Slot,
                Ruolo = command.Ruolo,
                TeamRichiedenteId = command.TeamRichiedenteId,
                TeamDestinatarioId = dipendente.TeamId,
                RichiedenteId = command.RichiedenteId,
                Stato = inizioSlot <= adesso ? StatoRichiesta.Scaduta : StatoRichiesta.InAttesa,
                DecisaIl = inizioSlot <= adesso ? inizioSlot : null
            };

            var avviso = richiesta.Stato == StatoRichiesta.InAttesa &&
                await _dbContext.Richieste.AnyAsync(r =>
                    r.Data == command.Data &&
                    r.Slot == command.Slot &&
                    r.TeamRichiedenteId != command.TeamRichiedenteId &&
                    r.Stato == StatoRichiesta.InAttesa);

            _dbContext.Richieste.Add(richiesta);
            await _dbContext.SaveChangesAsync();

            return new RichiestaDTO
            {
                Id = richiesta.Id,
                Stato = richiesta.Stato,
                TeamDestinatarioId = richiesta.TeamDestinatarioId,
                AvvisoRichiestaAltroTeam = avviso
            };
        }

        public async Task<RichiestaDTO> AccettaAsync(Guid id, Guid decisaDaId, DateTime? adesso = null)
        {
            var richiesta = await InAttesa(id, adesso ?? DateTime.Now);
            if (richiesta.Stato == StatoRichiesta.InAttesa)
            {
                var assegnazione = await _dbContext.AssegnazioniTeam.SingleOrDefaultAsync(a =>
                    a.BarcaId == richiesta.BarcaId && a.Data == richiesta.Data && a.Slot == richiesta.Slot);

                if (assegnazione == null)
                {
                    assegnazione = new AssegnazioneTeam
                    {
                        BarcaId = richiesta.BarcaId,
                        Data = richiesta.Data,
                        Slot = richiesta.Slot,
                        TeamId = richiesta.TeamRichiedenteId,
                        Origine = OrigineAssegnazione.Capogruppo
                    };
                    _dbContext.AssegnazioniTeam.Add(assegnazione);
                }
                else if (assegnazione.TeamId != richiesta.TeamRichiedenteId)
                {
                    throw new InvalidOperationException("Lo slot è già assegnato a un altro team.");
                }

                var giaAssegnata = await _dbContext.AssegnazioniPersone.AnyAsync(p =>
                    p.DipendenteId == richiesta.DipendenteId &&
                    p.AssegnazioneTeam.Data == richiesta.Data &&
                    p.AssegnazioneTeam.Slot == richiesta.Slot);
                if (giaAssegnata)
                    throw new InvalidOperationException("La persona è già assegnata in questo slot.");

                _dbContext.AssegnazioniPersone.Add(new AssegnazionePersona
                {
                    AssegnazioneTeam = assegnazione,
                    DipendenteId = richiesta.DipendenteId,
                    Ruolo = richiesta.Ruolo
                });
                richiesta.Stato = StatoRichiesta.Accettata;
                richiesta.DecisaDaId = decisaDaId;
                richiesta.DecisaIl = adesso ?? DateTime.Now;
            }

            await _dbContext.SaveChangesAsync();
            return DTO(richiesta, false);
        }

        public async Task<RichiestaDTO> RifiutaAsync(Guid id, Guid decisaDaId, DateTime? adesso = null)
        {
            var richiesta = await InAttesa(id, adesso ?? DateTime.Now);
            if (richiesta.Stato == StatoRichiesta.InAttesa)
            {
                richiesta.Stato = StatoRichiesta.Rifiutata;
                richiesta.DecisaDaId = decisaDaId;
                richiesta.DecisaIl = adesso ?? DateTime.Now;
            }

            await _dbContext.SaveChangesAsync();
            return DTO(richiesta, false);
        }

        public async Task<int> ScadiAsync(DateTime adesso)
        {
            var richieste = await _dbContext.Richieste
                .Where(r => r.Stato == StatoRichiesta.InAttesa)
                .ToListAsync();

            var scadute = richieste.Where(r => InizioSlot(r.Data, r.Slot) <= adesso).ToList();
            foreach (var richiesta in scadute)
            {
                richiesta.Stato = StatoRichiesta.Scaduta;
                richiesta.DecisaIl = InizioSlot(richiesta.Data, richiesta.Slot);
            }

            await _dbContext.SaveChangesAsync();
            return scadute.Count;
        }

        private async Task<Richiesta> InAttesa(Guid id, DateTime adesso)
        {
            var richiesta = await _dbContext.Richieste.SingleAsync(r => r.Id == id);
            if (richiesta.Stato != StatoRichiesta.InAttesa)
            {
                if (richiesta.Stato == StatoRichiesta.Scaduta)
                    return richiesta;
                throw new InvalidOperationException("La richiesta non è più in attesa.");
            }

            var inizio = InizioSlot(richiesta.Data, richiesta.Slot);
            if (inizio <= adesso)
            {
                richiesta.Stato = StatoRichiesta.Scaduta;
                richiesta.DecisaIl = inizio;
            }

            return richiesta;
        }

        private static DateTime InizioSlot(DateOnly data, Slot slot) =>
            data.ToDateTime(TimeOnly.MinValue).AddHours(slot.OraInizio());

        private static RichiestaDTO DTO(Richiesta richiesta, bool avviso) => new()
        {
            Id = richiesta.Id,
            Stato = richiesta.Stato,
            TeamDestinatarioId = richiesta.TeamDestinatarioId,
            AvvisoRichiestaAltroTeam = avviso
        };
    }
}
