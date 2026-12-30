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
    // «Segna come non svolto» (#118, D39): il supervisore corregge le ore di una persona su un turno già iniziato.
    public class SegnaNonSvoltoCommand
    {
        public Guid AssegnazionePersonaId { get; set; }
        public required DateTimeOffset Istante { get; set; }
    }

    public class AnnullaNonSvoltoCommand
    {
        public Guid AssegnazionePersonaId { get; set; }
        public required DateTimeOffset Istante { get; set; }

        // Le notifiche create dal comando: servono per ritirarle o correggerle.
        public List<Guid> NotificaIds { get; set; } = new();
    }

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

    public class EsitoNonSvoltoDTO
    {
        public Guid AssegnazionePersonaId { get; set; }
        public string NomeDipendente { get; set; }
        public DateOnly Data { get; set; }
        public List<Guid> NotificaIds { get; set; } = new();
        public Dictionary<Guid, List<Guid>> NotifichePerDipendente { get; set; } = new();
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

        // Si può segnare solo un turno già iniziato (passato o in corso); un turno futuro è ancora «previsto».
        public async Task<EsitoNonSvoltoDTO> Handle(SegnaNonSvoltoCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var turno = await CaricaTurnoPersona(cmd.AssegnazionePersonaId, tracking: true);
            VerificaSegnabile(turno, cmd.Istante);

            var assegnazione = turno.AssegnazioneTeam;
            turno.NonSvolto = true;
            var notifica = NotificheService.PreparaCorrezioneOre(turno.DipendenteId, assegnazione.Data, assegnazione.Slot,
                assegnazione.Barca.Nome, assegnazione.Barca.Sito.Nome, true, cmd.Istante);
            _dbContext.Notifiche.Add(notifica);

            var esito = EsitoDi(turno);
            NotificheService.RegistraNotifica(esito.NotificaIds, esito.NotifichePerDipendente, turno.DipendenteId, notifica.Id);
            await Salva(assegnazione);
            return esito;
        }

        public async Task<EsitoNonSvoltoDTO> Handle(AnnullaNonSvoltoCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var turno = await CaricaTurnoPersona(cmd.AssegnazionePersonaId, tracking: true);
            if (!turno.NonSvolto)
                throw new OperazioneNonConsentitaException("Il turno non risulta più segnato come non svolto.");

            var assegnazione = turno.AssegnazioneTeam;
            turno.NonSvolto = false;
            var notifiche = await NotificheService.PreparaAnnullamentoCorrezioneOre(_dbContext, cmd.NotificaIds,
                turno.DipendenteId, assegnazione.Data, assegnazione.Slot, assegnazione.Barca.Nome,
                assegnazione.Barca.Sito.Nome, cmd.Istante);

            var esito = EsitoDi(turno);
            foreach (var notifica in notifiche)
                NotificheService.RegistraNotifica(esito.NotificaIds, esito.NotifichePerDipendente, notifica.DipendenteId, notifica.Id);
            await Salva(assegnazione);
            return esito;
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

        private static EsitoNonSvoltoDTO EsitoDi(AssegnazionePersona turno) => new()
        {
            AssegnazionePersonaId = turno.Id,
            NomeDipendente = turno.Dipendente.Utente.NomeCompleto,
            Data = turno.AssegnazioneTeam.Data
        };

        private Task Salva(AssegnazioneTeam assegnazione) =>
            TeamMutationGate.Shared.SalvaSlot(_dbContext, new ChiaveSlot(assegnazione.BarcaId, assegnazione.Data, assegnazione.Slot));
    }
}
