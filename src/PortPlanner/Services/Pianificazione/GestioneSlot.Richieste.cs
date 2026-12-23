using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Pianificazione
{
    // "Richiedi dipendenti da altri team" della 2.1 del capogruppo.
    public class CandidatiDaRichiedereQuery
    {
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Ruolo Ruolo { get; set; }
        public Guid TeamRichiedenteId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    // Di chi è di un altro team il capogruppo vede solo questo: niente ore, preferenze, tipo di assenza
    // né testo degli avvisi.
    public class CandidatoDaRichiedereDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }

        // Vuoto per chi è senza team: la richiesta va al supervisore.
        public string TeamNome { get; set; }

        public PatenteRuoloDTO Patente { get; set; }
        public GruppoCandidato Gruppo { get; set; }

        // Se c'è, la persona non si può richiedere.
        public string MotivoNonDisponibile { get; set; }

        public bool Assente { get; set; }
        public bool HaAvvisiSuiTurni { get; set; }

        // C'è già una richiesta in attesa di questo team per la persona e lo slot.
        public bool Inviata { get; set; }

        public bool RichiestaDaAltroTeam { get; set; }
        public bool RifiutataInPrecedenza { get; set; }
    }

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
        // Restituisce null se lo slot non esiste o non è del team che richiede.
        public async Task<List<CandidatoDaRichiedereDTO>> Query(CandidatiDaRichiedereQuery qry)
        {
            var delTeam = await _dbContext.AssegnazioniTeam.AnyAsync(a => a.BarcaId == qry.BarcaId && a.Data == qry.Data
                && a.Slot == qry.Slot && a.TeamId == qry.TeamRichiedenteId);
            if (!delTeam)
                return null;

            // Stessi candidati e stesso ordine del supervisore, poi si tolgono i dati riservati.
            var candidati = await Query(new CandidatiSlotQuery
            {
                BarcaId = qry.BarcaId,
                Data = qry.Data,
                Slot = qry.Slot,
                Ruolo = qry.Ruolo,
                Istante = qry.Istante
            });
            if (candidati == null)
                return null;

            var richieste = await _dbContext.Richieste
                .AsNoTracking()
                .Where(r => r.Data == qry.Data && r.Slot == qry.Slot && r.DipendenteId != null
                    && (r.Stato == StatoRichiesta.InAttesa || r.Stato == StatoRichiesta.Rifiutata))
                .ToListAsync();
            // Una richiesta in attesa vale solo finché lo slot non è iniziato.
            var inAttesa = richieste
                .Where(r => r.Stato == StatoRichiesta.InAttesa && RichiesteTempo.InizioSlot(r.Data, r.Slot) > qry.Istante)
                .ToList();

            return candidati.AltriTeam
                .Select(c =>
                {
                    var motivo = MotivoNonRichiedibile(c);
                    return new CandidatoDaRichiedereDTO
                    {
                        Id = c.Id,
                        Nome = c.Nome,
                        TeamNome = c.TeamNome,
                        Patente = c.Patente,
                        Gruppo = motivo == null ? c.Gruppo : GruppoCandidato.NonDisponibile,
                        MotivoNonDisponibile = motivo,
                        Assente = motivo == null && c.Assenza != null,
                        HaAvvisiSuiTurni = motivo == null && c.Avvisi.Count > 0,
                        Inviata = inAttesa.Any(r => r.DipendenteId == c.Id && r.TeamRichiedenteId == qry.TeamRichiedenteId),
                        RichiestaDaAltroTeam = inAttesa.Any(r => r.DipendenteId == c.Id && r.TeamRichiedenteId != qry.TeamRichiedenteId),
                        RifiutataInPrecedenza = richieste.Any(r => r.DipendenteId == c.Id && r.Stato == StatoRichiesta.Rifiutata
                            && r.TeamRichiedenteId == qry.TeamRichiedenteId)
                    };
                })
                // L'ordinamento è stabile: dentro ogni sezione resta quello di partenza.
                .OrderBy(c => c.Gruppo)
                .ToList();
        }

        private static string MotivoNonRichiedibile(CandidatoDTO candidato)
        {
            if (!candidato.Disponibile)
                return candidato.MotivoNonDisponibile.StartsWith("Occupato") ? "Non libero" : candidato.MotivoNonDisponibile;

            // Gli avvisi forti riguardano il contratto: il motivo non si dice.
            if (candidato.AvvisiForti.Count > 0)
                return "Non richiedibile in questa data";

            return candidato.FuoriCompetenza;
        }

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

            RichiestaDTO richiesta;
            try
            {
                richiesta = await _richieste.Handle(new CreaRichiestaCommand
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
            }
            catch (InvalidOperationException ex)
            {
                // Le regole del servizio richieste diventano un messaggio per l'utente.
                throw new OperazioneNonConsentitaException(ex.Message);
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
