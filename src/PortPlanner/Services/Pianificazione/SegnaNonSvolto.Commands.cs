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
