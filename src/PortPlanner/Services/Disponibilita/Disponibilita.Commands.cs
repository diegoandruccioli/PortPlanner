using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Disponibilita
{
    // Comando per salvare tutti i giorni di una settimana.
    public class SalvaDisponibilitaCommand
    {
        public Guid DipendenteId { get; set; }
        public DateOnly InizioSettimana { get; set; }
        public DateOnly Oggi { get; set; }
        public List<DisponibilitaGiornoDTO> Giorni { get; set; } = new();
    }

    // Comando per sostituire le preferenze di slot di un dipendente.
    public class SalvaPreferenzeSlotCommand
    {
        public Guid DipendenteId { get; set; }
        public List<Slot> Slot { get; set; } = new();
    }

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

    // Gestisce disponibilità settimanali e preferenze di slot dei dipendenti.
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

        public async Task<DisponibilitaSettimanaDTO> Handle(SalvaDisponibilitaCommand cmd)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            VerificaInizioSettimana(cmd.InizioSettimana);
            VerificaIntervallo(cmd.InizioSettimana, cmd.Oggi);

            var inizioSettimanaOggi = cmd.Oggi.InizioSettimana();
            if (cmd.InizioSettimana < inizioSettimanaOggi)
                throw new OperazioneNonConsentitaException("Non è possibile modificare una settimana passata.");

            var dipendente = await _dbContext.Dipendenti
                .SingleOrDefaultAsync(d => d.Id == cmd.DipendenteId);
            if (dipendente == null)
                throw new OperazioneNonConsentitaException("Il dipendente non esiste.");
            VerificaContrattoAChiamata(dipendente);
            VerificaGiorni(cmd.InizioSettimana, cmd.Giorni);

            var fineSettimana = cmd.InizioSettimana.FineSettimana();
            var righe = await _dbContext.DisponibilitaGiorni
                .Where(d => d.DipendenteId == cmd.DipendenteId
                    && d.Data >= cmd.InizioSettimana && d.Data <= fineSettimana)
                .ToListAsync();
            VerificaUnicitaDisponibilita(righe);
            var righePrecedenti = righe.Select(r => new DisponibilitaRigaSnapshotDTO
            {
                Id = r.Id,
                Data = r.Data,
                Disponibile = r.Disponibile
            }).ToList();

            var rilevamenti = await RilevaGiorni(cmd.DipendenteId, cmd.InizioSettimana);
            var protetti = new Dictionary<DateOnly, bool>();
            foreach (var giorno in cmd.Giorni)
            {
                var (haAssenza, haTurno) = rilevamenti[giorno.Data];
                var stato = StatoGiorno(giorno.Data, cmd.Oggi, haAssenza, haTurno, giorno.Disponibile);
                if (!stato.Modificabile)
                {
                    if (giorno.Disponibile != stato.Disponibile)
                        throw new OperazioneNonConsentitaException(
                            haAssenza
                                ? $"Il giorno {giorno.Data:yyyy-MM-dd} è coperto da un'assenza approvata."
                                : stato.GiornoPassato
                                    ? $"Il giorno {giorno.Data:yyyy-MM-dd} è passato."
                                : $"Il giorno {giorno.Data:yyyy-MM-dd} ha già un turno assegnato.");
                    protetti.Add(giorno.Data, stato.Disponibile);
                }
            }

            foreach (var giorno in cmd.Giorni.Where(g => !protetti.ContainsKey(g.Data)))
            {
                var riga = righe.SingleOrDefault(r => r.Data == giorno.Data);
                if (riga == null)
                {
                    _dbContext.DisponibilitaGiorni.Add(new DisponibilitaGiorno
                    {
                        DipendenteId = cmd.DipendenteId,
                        Data = giorno.Data,
                        Disponibile = giorno.Disponibile
                    });
                }
                else
                {
                    riga.Disponibile = giorno.Disponibile;
                }
            }

            await _dbContext.SaveChangesAsync();
            var settimana = await Query(new DisponibilitaSettimanaQuery
            {
                DipendenteId = cmd.DipendenteId,
                InizioSettimana = cmd.InizioSettimana,
                Oggi = cmd.Oggi
            });
            var righeDopoSalvataggio = await _dbContext.DisponibilitaGiorni
                .Where(d => d.DipendenteId == cmd.DipendenteId
                    && d.Data >= cmd.InizioSettimana && d.Data <= fineSettimana)
                .OrderBy(d => d.Data)
                .Select(d => new DisponibilitaRigaSnapshotDTO
                {
                    Id = d.Id,
                    Data = d.Data,
                    Disponibile = d.Disponibile
                })
                .ToListAsync();
            settimana.Snapshot = new RipristinaDisponibilitaCommand
            {
                DipendenteId = cmd.DipendenteId,
                InizioSettimana = cmd.InizioSettimana,
                GiorniPrecedenti = righePrecedenti,
                GiorniDopoSalvataggio = righeDopoSalvataggio
            };
            return settimana;
        }

        public async Task<PreferenzeSlotDTO> Handle(SalvaPreferenzeSlotCommand cmd)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            if (!await _dbContext.Dipendenti.AnyAsync(d => d.Id == cmd.DipendenteId))
                throw new OperazioneNonConsentitaException("Il dipendente non esiste.");
            if (ErrorePreferenze(cmd.Slot) is string errore)
                throw new OperazioneNonConsentitaException(errore);

            var esistenti = await _dbContext.PreferenzeSlot
                .Where(p => p.DipendenteId == cmd.DipendenteId)
                .ToListAsync();
            var preferenzePrecedenti = esistenti.Select(p => p.Slot).OrderBy(s => s).ToList();
            _dbContext.PreferenzeSlot.RemoveRange(esistenti);
            _dbContext.PreferenzeSlot.AddRange(NuovePreferenze(cmd.DipendenteId, cmd.Slot));

            await _dbContext.SaveChangesAsync();
            var preferenze = await Query(new PreferenzeSlotQuery { DipendenteId = cmd.DipendenteId });
            preferenze.Snapshot = new RipristinaPreferenzeSlotCommand
            {
                DipendenteId = cmd.DipendenteId,
                PreferenzePrecedenti = preferenzePrecedenti,
                PreferenzeDopoSalvataggio = preferenze.Slot.ToList()
            };
            return preferenze;
        }

        internal static string ErrorePreferenze(IReadOnlyCollection<Slot> slot)
        {
            if (slot == null || slot.Any(s => !Enum.IsDefined(s)))
                return "Una preferenza contiene uno slot non valido.";
            return slot.Distinct().Count() != slot.Count ? "Uno slot preferito non può essere ripetuto." : null;
        }

        internal static IEnumerable<PreferenzaSlot> NuovePreferenze(Guid id, IEnumerable<Slot> slot) =>
            slot.Select(s => new PreferenzaSlot { DipendenteId = id, Slot = s });

        private static void VerificaGiorni(DateOnly inizioSettimana, List<DisponibilitaGiornoDTO> giorni)
        {
            if (giorni == null || giorni.Count != 7
                || giorni.Select(g => g.Data).Distinct().Count() != 7
                || giorni.Any(g => g.Data < inizioSettimana || g.Data > inizioSettimana.FineSettimana())
                || Enumerable.Range(0, 7).Any(giorno =>
                    !giorni.Any(g => g.Data == inizioSettimana.AddDays(giorno))))
                throw new OperazioneNonConsentitaException("La disponibilità deve contenere una sola voce per ciascuno dei sette giorni.");
        }

        public static bool SettimanaNellIntervallo(DateOnly inizioSettimana, DateOnly oggi)
        {
            var inizioSettimanaOggi = oggi.InizioSettimana();
            return inizioSettimana >= inizioSettimanaOggi.AddDays(-7)
                && inizioSettimana <= inizioSettimanaOggi.AddDays(84);
        }

        private static void VerificaIntervallo(DateOnly inizioSettimana, DateOnly oggi)
        {
            if (!SettimanaNellIntervallo(inizioSettimana, oggi))
                throw new OperazioneNonConsentitaException("La settimana richiesta è fuori dall'intervallo consentito.");
        }

    }
}
