using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Disponibilita
{
    // Parametri per leggere la disponibilità di una settimana.
    public class DisponibilitaSettimanaQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly InizioSettimana { get; set; }
        public DateOnly Oggi { get; set; }
    }

    // Dati di un singolo giorno della disponibilità settimanale.
    public class DisponibilitaGiornoDTO
    {
        public DateOnly Data { get; set; }
        public bool Disponibile { get; set; }
        public bool Modificabile { get; set; }
        public bool HaTurno { get; set; }
        public bool HaAssenzaApprovata { get; set; }
        public bool GiornoPassato { get; set; }
    }

    // Dati della disponibilità di una settimana.
    public class DisponibilitaSettimanaDTO
    {
        public Guid DipendenteId { get; set; }
        public DateOnly InizioSettimana { get; set; }
        public List<DisponibilitaGiornoDTO> Giorni { get; set; } = new();
        public RipristinaDisponibilitaCommand Snapshot { get; set; }
    }

    // Parametri per leggere le preferenze di slot di un dipendente.
    public class PreferenzeSlotQuery
    {
        public Guid DipendenteId { get; set; }
    }

    // Preferenze di slot esposte dal servizio.
    public class PreferenzeSlotDTO
    {
        public Guid DipendenteId { get; set; }
        public List<Slot> Slot { get; set; } = new();
        public RipristinaPreferenzeSlotCommand Snapshot { get; set; }
    }

    // Legge la disponibilità settimanale e le preferenze di slot.
    public partial class DisponibilitaService
    {
        public async Task<DisponibilitaSettimanaDTO> Query(DisponibilitaSettimanaQuery qry)
        {
            VerificaInizioSettimana(qry.InizioSettimana);
            if (qry.InizioSettimana > DateOnly.MaxValue.AddDays(-6))
                throw new OperazioneNonConsentitaException("La settimana richiesta non è valida.");

            var dipendente = await _dbContext.Dipendenti
                .SingleOrDefaultAsync(d => d.Id == qry.DipendenteId);
            if (dipendente == null)
                throw new OperazioneNonConsentitaException("Il dipendente non esiste.");
            VerificaContrattoAChiamata(dipendente);

            var fineSettimana = qry.InizioSettimana.FineSettimana();
            var righe = await _dbContext.DisponibilitaGiorni
                .Where(d => d.DipendenteId == qry.DipendenteId
                    && d.Data >= qry.InizioSettimana && d.Data <= fineSettimana)
                .ToListAsync();
            VerificaUnicitaDisponibilita(righe);

            var rilevamenti = await RilevaGiorni(qry.DipendenteId, qry.InizioSettimana);

            var result = new DisponibilitaSettimanaDTO
            {
                DipendenteId = qry.DipendenteId,
                InizioSettimana = qry.InizioSettimana
            };

            for (var giorno = 0; giorno < 7; giorno++)
            {
                var data = qry.InizioSettimana.AddDays(giorno);
                var (haAssenza, haTurno) = rilevamenti[data];
                var disponibilita = righe.SingleOrDefault(r => r.Data == data);
                result.Giorni.Add(StatoGiorno(
                    data,
                    qry.Oggi,
                    haAssenza,
                    haTurno,
                    disponibilita?.Disponibile == true));
            }

            return result;
        }

        public async Task<PreferenzeSlotDTO> Query(PreferenzeSlotQuery qry)
        {
            if (!await _dbContext.Dipendenti.AnyAsync(d => d.Id == qry.DipendenteId))
                throw new OperazioneNonConsentitaException("Il dipendente non esiste.");

            return new PreferenzeSlotDTO
            {
                DipendenteId = qry.DipendenteId,
                Slot = await _dbContext.PreferenzeSlot
                    .Where(p => p.DipendenteId == qry.DipendenteId)
                    .OrderBy(p => p.Slot)
                    .Select(p => p.Slot)
                    .ToListAsync()
            };
        }
    }
}
