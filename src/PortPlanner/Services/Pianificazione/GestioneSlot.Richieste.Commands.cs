using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Pianificazione
{
    public class RichiediDipendenteCommand : ComandoSlot
    {
        public Guid DipendenteId { get; set; }
        public Ruolo Ruolo { get; set; }

        // Chi è collegato: lo decide il server.
        public Guid RichiedenteId { get; set; }
    }

    public class EsitoRichiestaDTO
    {
        public Guid RichiestaId { get; set; }

        // Vuoti se la richiesta va al supervisore.
        public string CapogruppoDestinatario { get; set; }
        public string TeamDestinatario { get; set; }
    }

    public partial class PianificazioneService
    {
        public async Task<EsitoRichiestaDTO> Handle(RichiediDipendenteCommand cmd)
        {
            var turno = await SlotModificabile(cmd)
                ?? throw new OperazioneNonConsentitaException("Nello slot non c'è un team.");
            if (RichiesteTempo.InizioSlot(cmd.Data, cmd.Slot) <= cmd.Istante)
                throw new OperazioneNonConsentitaException("Lo slot è già iniziato: non si possono richiedere dipendenti.");

            // Si può richiedere solo chi il pannello lascia scegliere.
            var candidati = await Query(new CandidatiDaRichiedereQuery
            {
                BarcaId = cmd.BarcaId,
                Data = cmd.Data,
                Slot = cmd.Slot,
                Ruolo = cmd.Ruolo,
                TeamRichiedenteId = turno.TeamId,
                Istante = cmd.Istante
            });
            var candidato = candidati?.SingleOrDefault(c => c.Id == cmd.DipendenteId)
                ?? throw new OperazioneNonConsentitaException("Questa persona non si può richiedere.");
            if (candidato.MotivoNonDisponibile != null)
                throw new OperazioneNonConsentitaException($"{candidato.Nome}: {candidato.MotivoNonDisponibile.ToLowerInvariant()}.");
            if (candidato.Inviata)
                throw new OperazioneNonConsentitaException($"La richiesta per {candidato.Nome} è già in attesa.");

            // Il gate serve solo alla creazione: i candidati si leggono fuori.
            Richiesta richiesta;
            using (await TeamMutationGate.Shared.EntraAsync())
            {
                (richiesta, _) = await Richiesta.Crea(_dbContext, new CreaRichiestaCommand
                {
                    DipendenteId = cmd.DipendenteId,
                    BarcaId = cmd.BarcaId,
                    Data = cmd.Data,
                    Slot = cmd.Slot,
                    Ruolo = cmd.Ruolo,
                    TeamRichiedenteId = turno.TeamId,
                    RichiedenteId = cmd.RichiedenteId,
                    Istante = cmd.Istante
                });
                await _dbContext.SaveChangesAsync();
            }

            var destinatario = await _dbContext.Utenti
                .Include(u => u.Dipendente).ThenInclude(d => d.Team)
                .SingleAsync(u => u.Id == richiesta.DestinatarioId);

            return new EsitoRichiestaDTO
            {
                RichiestaId = richiesta.Id,
                CapogruppoDestinatario = destinatario.IsSupervisore ? null : destinatario.NomeBreve,
                TeamDestinatario = destinatario.IsSupervisore ? null : destinatario.Dipendente.Team.Nome
            };
        }
    }
}
