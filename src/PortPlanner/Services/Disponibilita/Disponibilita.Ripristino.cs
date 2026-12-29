using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services.GestioneTeam;

namespace PortPlanner.Services.Disponibilita
{
    // Riga persistita della disponibilità inclusa in uno snapshot.
    public class DisponibilitaRigaSnapshotDTO
    {
        public Guid Id { get; set; }
        public DateOnly Data { get; set; }
        public bool Disponibile { get; set; }
    }

    // Dati necessari per ripristinare una settimana di disponibilità.
    public class RipristinaDisponibilitaCommand
    {
        public Guid DipendenteId { get; set; }
        public DateOnly InizioSettimana { get; set; }
        public List<DisponibilitaRigaSnapshotDTO> GiorniPrecedenti { get; set; } = new();
        public List<DisponibilitaRigaSnapshotDTO> GiorniDopoSalvataggio { get; set; } = new();
    }

    // Esito del ripristino della disponibilità.
    public class RipristinaDisponibilitaDTO
    {
        public List<DisponibilitaGiornoDTO> Giorni { get; set; } = new();
    }

    // Dati necessari per ripristinare le preferenze di slot.
    public class RipristinaPreferenzeSlotCommand
    {
        public Guid DipendenteId { get; set; }
        public List<PortPlanner.Services.Shared.Slot> PreferenzePrecedenti { get; set; } = new();
        public List<PortPlanner.Services.Shared.Slot> PreferenzeDopoSalvataggio { get; set; } = new();
    }

    // Esito del ripristino delle preferenze di slot.
    public class RipristinaPreferenzeSlotDTO
    {
        public List<PortPlanner.Services.Shared.Slot> Slot { get; set; } = new();
    }

    public partial class DisponibilitaService
    {
        public async Task<RipristinaDisponibilitaDTO> Handle(RipristinaDisponibilitaCommand cmd)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            VerificaInizioSettimana(cmd.InizioSettimana);
            if (cmd.InizioSettimana > DateOnly.MaxValue.AddDays(-6))
                throw new OperazioneNonConsentitaException("La settimana richiesta non è valida.");
            VerificaRigheSnapshot(cmd.GiorniPrecedenti, cmd.InizioSettimana);
            VerificaRigheSnapshot(cmd.GiorniDopoSalvataggio, cmd.InizioSettimana);

            var dipendente = await _dbContext.Dipendenti
                .SingleOrDefaultAsync(d => d.Id == cmd.DipendenteId);
            if (dipendente == null)
                throw new OperazioneNonConsentitaException("Il dipendente non esiste.");
            VerificaContrattoAChiamata(dipendente);

            var fineSettimana = cmd.InizioSettimana.FineSettimana();
            var righe = await _dbContext.DisponibilitaGiorni
                .Where(d => d.DipendenteId == cmd.DipendenteId
                    && d.Data >= cmd.InizioSettimana && d.Data <= fineSettimana)
                .ToListAsync();
            if (!StatoCorrisponde(righe, cmd.GiorniDopoSalvataggio))
                throw new OperazioneNonConsentitaException("Lo stato della disponibilità è cambiato; annullamento non disponibile.");

            var precedenti = cmd.GiorniPrecedenti.ToDictionary(g => g.Data);
            foreach (var riga in righe)
            {
                if (!precedenti.TryGetValue(riga.Data, out var precedente))
                    _dbContext.DisponibilitaGiorni.Remove(riga);
                else
                    riga.Disponibile = precedente.Disponibile;
            }

            var dateCorrenti = righe.Select(r => r.Data).ToHashSet();
            foreach (var precedente in cmd.GiorniPrecedenti.Where(g => !dateCorrenti.Contains(g.Data)))
            {
                _dbContext.DisponibilitaGiorni.Add(new DisponibilitaGiorno
                {
                    Id = precedente.Id,
                    DipendenteId = cmd.DipendenteId,
                    Data = precedente.Data,
                    Disponibile = precedente.Disponibile
                });
            }

            await _dbContext.SaveChangesAsync();
            var settimana = await Query(new DisponibilitaSettimanaQuery
            {
                DipendenteId = cmd.DipendenteId,
                InizioSettimana = cmd.InizioSettimana
            });
            return new RipristinaDisponibilitaDTO { Giorni = settimana.Giorni };
        }

        public async Task<RipristinaPreferenzeSlotDTO> Handle(RipristinaPreferenzeSlotCommand cmd)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            if (cmd.PreferenzePrecedenti == null || cmd.PreferenzeDopoSalvataggio == null
                || ErrorePreferenze(cmd.PreferenzePrecedenti) != null
                || ErrorePreferenze(cmd.PreferenzeDopoSalvataggio) != null)
                throw new OperazioneNonConsentitaException("Lo snapshot delle preferenze non è valido.");
            if (!await _dbContext.Dipendenti.AnyAsync(d => d.Id == cmd.DipendenteId))
                throw new OperazioneNonConsentitaException("Il dipendente non esiste.");

            var righe = await _dbContext.PreferenzeSlot
                .Where(p => p.DipendenteId == cmd.DipendenteId)
                .ToListAsync();
            if (!righe.Select(p => p.Slot).OrderBy(s => s)
                .SequenceEqual(cmd.PreferenzeDopoSalvataggio.OrderBy(s => s)))
                throw new OperazioneNonConsentitaException("Lo stato delle preferenze è cambiato; annullamento non disponibile.");

            _dbContext.PreferenzeSlot.RemoveRange(righe);
            _dbContext.PreferenzeSlot.AddRange(NuovePreferenze(cmd.DipendenteId, cmd.PreferenzePrecedenti));
            await _dbContext.SaveChangesAsync();
            var preferenze = await Query(new PreferenzeSlotQuery { DipendenteId = cmd.DipendenteId });
            return new RipristinaPreferenzeSlotDTO { Slot = preferenze.Slot };
        }

        private static void VerificaRigheSnapshot(
            List<DisponibilitaRigaSnapshotDTO> righe,
            DateOnly inizioSettimana)
        {
            if (righe == null || righe.Any(r => r == null || r.Id == Guid.Empty
                || r.Data < inizioSettimana || r.Data > inizioSettimana.FineSettimana())
                || righe.Select(r => r.Data).Distinct().Count() != righe.Count)
                throw new OperazioneNonConsentitaException("Lo snapshot della disponibilità non è valido.");
        }

        private static bool StatoCorrisponde(
            List<DisponibilitaGiorno> righe,
            List<DisponibilitaRigaSnapshotDTO> snapshot)
        {
            var correnti = righe.OrderBy(r => r.Data).ToList();
            var salvate = snapshot.OrderBy(r => r.Data).ToList();
            return correnti.Count == salvate.Count
                && correnti.Zip(salvate).All(coppia =>
                    coppia.First.Id == coppia.Second.Id
                    && coppia.First.Data == coppia.Second.Data
                    && coppia.First.Disponibile == coppia.Second.Disponibile);
        }
    }
}
