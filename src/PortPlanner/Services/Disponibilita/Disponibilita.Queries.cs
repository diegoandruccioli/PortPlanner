using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Services.Disponibilita
{
    // Parametri per leggere la disponibilità di una settimana.
    public class DisponibilitaSettimanaQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly InizioSettimana { get; set; }
    }

    // Dati di un singolo giorno della disponibilità settimanale.
    public class DisponibilitaGiornoDTO
    {
        public DateOnly Data { get; set; }
        public bool Disponibile { get; set; }
        public bool Modificabile { get; set; }
        public bool HaTurno { get; set; }
        public bool HaAssenzaApprovata { get; set; }
    }

    // Dati della disponibilità di una settimana.
    public class DisponibilitaSettimanaDTO
    {
        public Guid DipendenteId { get; set; }
        public DateOnly InizioSettimana { get; set; }
        public List<DisponibilitaGiornoDTO> Giorni { get; set; } = new();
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
    }

    // Legge la disponibilità settimanale e le preferenze di slot.
    public partial class DisponibilitaService
    {
        public async Task<DisponibilitaSettimanaDTO> Query(DisponibilitaSettimanaQuery qry)
        {
            if (qry.InizioSettimana.DayOfWeek != DayOfWeek.Monday)
                throw new InvalidOperationException("La settimana deve iniziare di lunedì.");

            var dipendente = await _dbContext.Dipendenti
                .SingleOrDefaultAsync(d => d.Id == qry.DipendenteId);
            if (dipendente == null)
                throw new InvalidOperationException("Il dipendente non esiste.");
            VerificaContrattoAChiamata(dipendente);

            var fineSettimana = qry.InizioSettimana.AddDays(6);
            var righe = await _dbContext.DisponibilitaGiorni
                .Where(d => d.DipendenteId == qry.DipendenteId
                    && d.Data >= qry.InizioSettimana && d.Data <= fineSettimana)
                .ToListAsync();
            VerificaUnicitaDisponibilita(righe);

            var giorniConTurno = await _dbContext.AssegnazioniPersone
                .Where(a => a.DipendenteId == qry.DipendenteId && !a.NonSvolto
                    && a.AssegnazioneTeam.Data >= qry.InizioSettimana
                    && a.AssegnazioneTeam.Data <= fineSettimana)
                .Select(a => a.AssegnazioneTeam.Data)
                .Distinct()
                .ToListAsync();

            var result = new DisponibilitaSettimanaDTO
            {
                DipendenteId = qry.DipendenteId,
                InizioSettimana = qry.InizioSettimana
            };

            for (var giorno = 0; giorno < 7; giorno++)
            {
                var data = qry.InizioSettimana.AddDays(giorno);
                var assenze = await _assenzeService.Query(new AssenzeDelGiornoQuery { Data = data });
                var haAssenza = assenze.Any(a =>
                    a.DipendenteId == qry.DipendenteId && a.Dal <= data && a.Al >= data);
                var haTurno = giorniConTurno.Contains(data);
                var disponibilita = righe.SingleOrDefault(r => r.Data == data);

                result.Giorni.Add(new DisponibilitaGiornoDTO
                {
                    Data = data,
                    Disponibile = haAssenza ? false : haTurno || disponibilita?.Disponibile == true,
                    Modificabile = !haAssenza && !haTurno,
                    HaTurno = haTurno,
                    HaAssenzaApprovata = haAssenza
                });
            }

            return result;
        }

        public async Task<PreferenzeSlotDTO> Query(PreferenzeSlotQuery qry)
        {
            if (!await _dbContext.Dipendenti.AnyAsync(d => d.Id == qry.DipendenteId))
                throw new InvalidOperationException("Il dipendente non esiste.");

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
