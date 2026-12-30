using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Pianificazione
{
    // Per la conferma 106: l'effetto sulle ore prima di segnare.
    public class NonSvoltoAnteprimaQuery
    {
        public Guid AssegnazionePersonaId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class NonSvoltoAnteprimaDTO
    {
        public string NomeDipendente { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public string Barca { get; set; }
        public string Sito { get; set; }
        public int OreSettimanaPrima { get; set; }
        public int OreSettimanaDopo { get; set; }
        public int OreMesePrima { get; set; }
        public int OreMeseDopo { get; set; }
    }

    public partial class PianificazioneService
    {
        public async Task<NonSvoltoAnteprimaDTO> Query(NonSvoltoAnteprimaQuery qry)
        {
            var turno = await CaricaTurnoPersona(qry.AssegnazionePersonaId, tracking: false);
            VerificaSegnabile(turno, qry.Istante);

            var ore = await ValidazioneService.RiepilogoOre(_dbContext, new RiepilogoOreQuery
            {
                DipendenteId = turno.DipendenteId, Data = turno.AssegnazioneTeam.Data, Istante = qry.Istante
            });
            return new NonSvoltoAnteprimaDTO
            {
                NomeDipendente = turno.Dipendente.Utente.NomeCompleto,
                Data = turno.AssegnazioneTeam.Data,
                Slot = turno.AssegnazioneTeam.Slot,
                Barca = turno.AssegnazioneTeam.Barca.Nome,
                Sito = turno.AssegnazioneTeam.Barca.Sito.Nome,
                OreSettimanaPrima = ore.OreSettimana,
                OreSettimanaDopo = Math.Max(0, ore.OreSettimana - SlotExtensions.OreDiUnoSlot),
                OreMesePrima = ore.OreMese,
                OreMeseDopo = Math.Max(0, ore.OreMese - SlotExtensions.OreDiUnoSlot)
            };
        }

        private async Task<AssegnazionePersona> CaricaTurnoPersona(Guid assegnazionePersonaId, bool tracking)
        {
            var query = _dbContext.AssegnazioniPersone
                .Include(p => p.AssegnazioneTeam).ThenInclude(a => a.Barca).ThenInclude(b => b.Sito)
                .Include(p => p.Dipendente).ThenInclude(d => d.Utente)
                .Where(p => p.Id == assegnazionePersonaId);
            var turno = await (tracking ? query : query.AsNoTracking()).SingleOrDefaultAsync();
            return turno ?? throw new OperazioneNonConsentitaException("Il turno non esiste più: ricarica la pagina.");
        }

        private static void VerificaSegnabile(AssegnazionePersona turno, DateTimeOffset istante)
        {
            if (turno.NonSvolto)
                throw new OperazioneNonConsentitaException("Il turno è già segnato come non svolto.");

            var assegnazione = turno.AssegnazioneTeam;
            if (RichiesteTempo.InizioSlot(assegnazione.Data, assegnazione.Slot) > istante)
                throw new OperazioneNonConsentitaException("Il turno non è ancora iniziato: si può segnare come non svolto solo dopo l'inizio.");
        }
    }
}
