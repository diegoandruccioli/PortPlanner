using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.GestioneTeam;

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

    // Gestisce disponibilità settimanali e preferenze di slot dei dipendenti.
    public partial class DisponibilitaService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly AssenzeService _assenzeService;
        private readonly TeamMutationGate _gate;

        public DisponibilitaService(PortPlannerDbContext dbContext, AssenzeService assenzeService, TeamMutationGate gate = null)
        {
            _dbContext = dbContext;
            _assenzeService = assenzeService;
            _gate = gate ?? TeamMutationGate.Shared;
        }

        public async Task<DisponibilitaSettimanaDTO> Handle(SalvaDisponibilitaCommand cmd)
        {
            using var accesso = await _gate.EntraAsync();
            VerificaInizioSettimana(cmd.InizioSettimana);
            VerificaIntervallo(cmd.InizioSettimana, cmd.Oggi);

            var inizioSettimanaOggi = InizioSettimana(cmd.Oggi);
            if (cmd.InizioSettimana < inizioSettimanaOggi)
                throw new InvalidOperationException("Non è possibile modificare una settimana passata.");

            var dipendente = await _dbContext.Dipendenti
                .SingleOrDefaultAsync(d => d.Id == cmd.DipendenteId);
            if (dipendente == null)
                throw new InvalidOperationException("Il dipendente non esiste.");
            VerificaContrattoAChiamata(dipendente);
            VerificaGiorni(cmd.InizioSettimana, cmd.Giorni);

            var fineSettimana = cmd.InizioSettimana.AddDays(6);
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
                        throw new InvalidOperationException(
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
            using var accesso = await _gate.EntraAsync();
            if (!await _dbContext.Dipendenti.AnyAsync(d => d.Id == cmd.DipendenteId))
                throw new InvalidOperationException("Il dipendente non esiste.");
            if (ErrorePreferenze(cmd.Slot) is string errore)
                throw new InvalidOperationException(errore);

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

        private static void VerificaContrattoAChiamata(Dipendente dipendente)
        {
            if (dipendente.TipoContratto != TipoContratto.AChiamata)
                throw new InvalidOperationException("La disponibilità è prevista solo per i lavoratori a chiamata.");
        }

        private static void VerificaGiorni(DateOnly inizioSettimana, List<DisponibilitaGiornoDTO> giorni)
        {
            if (giorni == null || giorni.Count != 7
                || giorni.Select(g => g.Data).Distinct().Count() != 7
                || giorni.Any(g => g.Data < inizioSettimana || g.Data > inizioSettimana.AddDays(6))
                || Enumerable.Range(0, 7).Any(giorno =>
                    !giorni.Any(g => g.Data == inizioSettimana.AddDays(giorno))))
                throw new InvalidOperationException("La disponibilità deve contenere una sola voce per ciascuno dei sette giorni.");
        }

        public static DateOnly InizioSettimana(DateOnly data)
        {
            var giorniDaLunedi = ((int)data.DayOfWeek + 6) % 7;
            return data.AddDays(-giorniDaLunedi);
        }

        public static bool SettimanaNellIntervallo(DateOnly inizioSettimana, DateOnly oggi)
        {
            var inizioSettimanaOggi = InizioSettimana(oggi);
            return inizioSettimana >= inizioSettimanaOggi.AddDays(-7)
                && inizioSettimana <= inizioSettimanaOggi.AddDays(84);
        }

        private static void VerificaIntervallo(DateOnly inizioSettimana, DateOnly oggi)
        {
            if (!SettimanaNellIntervallo(inizioSettimana, oggi))
                throw new InvalidOperationException("La settimana richiesta è fuori dall'intervallo consentito.");
        }

        private async Task<Dictionary<DateOnly, (bool HaAssenza, bool HaTurno)>> RilevaGiorni(
            Guid dipendenteId,
            DateOnly inizioSettimana)
        {
            var fineSettimana = inizioSettimana.AddDays(6);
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
                var assenze = await _assenzeService.Query(new AssenzeDelGiornoQuery { Data = data });
                var haAssenza = assenze.Any(a =>
                    a.DipendenteId == dipendenteId && a.Dal <= data && a.Al >= data);
                result.Add(data, (haAssenza, giorniConTurno.Contains(data)));
            }

            return result;
        }

        private static void VerificaInizioSettimana(DateOnly data)
        {
            if (InizioSettimana(data) != data)
                throw new InvalidOperationException("La settimana deve iniziare di lunedì.");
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
                throw new InvalidOperationException("Esiste più di una disponibilità per lo stesso dipendente e giorno.");
        }
    }
}
