using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Shared;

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

        private static void VerificaContrattoAChiamata(Dipendente dipendente)
        {
            if (dipendente.TipoContratto != TipoContratto.AChiamata)
                throw new OperazioneNonConsentitaException("La disponibilità è prevista solo per i lavoratori a chiamata.");
        }

        private async Task<Dictionary<DateOnly, (bool HaAssenza, bool HaTurno)>> RilevaGiorni(
            Guid dipendenteId,
            DateOnly inizioSettimana)
        {
            var fineSettimana = inizioSettimana.FineSettimana();
            var giorniConTurno = await _dbContext.AssegnazioniPersone
                .Where(a => a.DipendenteId == dipendenteId && !a.NonSvolto
                    && a.AssegnazioneTeam.Data >= inizioSettimana
                    && a.AssegnazioneTeam.Data <= fineSettimana)
                .Select(a => a.AssegnazioneTeam.Data)
                .Distinct()
                .ToListAsync();
            var result = new Dictionary<DateOnly, (bool HaAssenza, bool HaTurno)>();

            for (var giorno = 0; giorno < 7; giorno++)
            {
                var data = inizioSettimana.AddDays(giorno);
                var assenze = await Assenza.DelGiorno(_dbContext, new AssenzeDelGiornoQuery { Data = data });
                var haAssenza = assenze.Any(a =>
                    a.DipendenteId == dipendenteId && a.Dal <= data && a.Al >= data);
                result.Add(data, (haAssenza, giorniConTurno.Contains(data)));
            }

            return result;
        }

        private static void VerificaInizioSettimana(DateOnly data)
        {
            if (data.InizioSettimana() != data)
                throw new OperazioneNonConsentitaException("La settimana deve iniziare di lunedì.");
        }

        private static DisponibilitaGiornoDTO StatoGiorno(
            DateOnly data,
            DateOnly oggi,
            bool haAssenza,
            bool haTurno,
            bool disponibile)
        {
            var passato = data < oggi;
            return new DisponibilitaGiornoDTO
            {
                Data = data,
                Disponibile = haAssenza || passato ? false : haTurno || disponibile,
                Modificabile = !haAssenza && !haTurno && !passato,
                HaTurno = haTurno,
                HaAssenzaApprovata = haAssenza,
                GiornoPassato = passato
            };
        }

        private static void VerificaUnicitaDisponibilita(List<DisponibilitaGiorno> righe)
        {
            if (righe.GroupBy(r => new { r.DipendenteId, r.Data }).Any(gruppo => gruppo.Count() > 1))
                throw new OperazioneNonConsentitaException("Esiste più di una disponibilità per lo stesso dipendente e giorno.");
        }
    }
}
