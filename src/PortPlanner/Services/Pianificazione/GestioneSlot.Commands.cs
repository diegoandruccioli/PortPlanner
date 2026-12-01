using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Pianificazione
{
    // I comandi della 2.1 cambiano le persone di un turno: il team e la sua origine restano quelli.
    public abstract class ComandoPersona : ComandoSlot
    {
        // Serve per le richieste, che valgono solo finché lo slot non è iniziato.
        public DateTimeOffset Istante { get; set; }
    }

    public class AggiungiPersonaCommand : ComandoPersona
    {
        public Guid DipendenteId { get; set; }
        public Ruolo Ruolo { get; set; }
    }

    // Chi entra prende il ruolo di chi esce.
    public class SostituisciPersonaCommand : ComandoPersona
    {
        public Guid EsceId { get; set; }
        public Guid EntraId { get; set; }
    }

    public class RimuoviPersonaCommand : ComandoPersona
    {
        public Guid DipendenteId { get; set; }
    }

    // L'"Annulla" del toast: fa l'operazione inversa solo sulle persone coinvolte, senza ricreare il turno,
    // così i collegamenti delle altre richieste restano.
    public class AnnullaPersonaCommand : ComandoPersona
    {
        // Chi era entrato e va tolto, vuoto se non era entrato nessuno.
        public Guid? Entrato { get; set; }

        // Chi era uscito e va rimesso, vuoto se non era uscito nessuno.
        public PersonaSalvataDTO Uscito { get; set; }

        // Le richieste toccate quando è uscito.
        public List<Guid> RichiestaIds { get; set; } = new();
    }

    public class EsitoPersonaDTO
    {
        // Quanto basta per annullare.
        public Guid? Entrato { get; set; }
        public PersonaSalvataDTO Uscito { get; set; }
        public List<Guid> RichiestaIds { get; set; } = new();

        // I nomi per il messaggio.
        public string NomeEntrato { get; set; }
        public string NomeUscito { get; set; }

        // Vuoto se chi entra ha patente e competenze per il ruolo.
        public string AnomaliaDiRuolo { get; set; }

        // Gli avvisi contrattuali di chi entra: non bloccano.
        public List<string> Avvisi { get; set; } = new();
    }

    public partial class PianificazioneService
    {
        public async Task<EsitoPersonaDTO> Handle(AggiungiPersonaCommand cmd)
        {
            var turno = await TurnoModificabile(cmd);
            var entra = await PersonaCheEntra(cmd, turno, cmd.DipendenteId, cmd.Ruolo);

            _dbContext.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                AssegnazioneTeamId = turno.Id,
                DipendenteId = entra.Id,
                Ruolo = cmd.Ruolo
            });
            await _dbContext.SaveChangesAsync();

            var esito = new EsitoPersonaDTO();
            await Descrivi(esito, cmd, entra, cmd.Ruolo);

            return esito;
        }

        public async Task<EsitoPersonaDTO> Handle(RimuoviPersonaCommand cmd)
        {
            var turno = await TurnoModificabile(cmd);
            var esce = await PersonaNelTurno(turno, cmd.DipendenteId);

            var esito = new EsitoPersonaDTO();
            await Togli(esito, cmd, turno, esce);
            await _dbContext.SaveChangesAsync();

            return esito;
        }

        public async Task<EsitoPersonaDTO> Handle(SostituisciPersonaCommand cmd)
        {
            var turno = await TurnoModificabile(cmd);
            var esce = await PersonaNelTurno(turno, cmd.EsceId);

            // Si controlla chi entra prima di toccare qualunque cosa.
            var entra = await PersonaCheEntra(cmd, turno, cmd.EntraId, esce.Ruolo);

            var esito = new EsitoPersonaDTO();
            await Togli(esito, cmd, turno, esce);
            _dbContext.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                AssegnazioneTeamId = turno.Id,
                DipendenteId = entra.Id,
                Ruolo = esce.Ruolo
            });
            await _dbContext.SaveChangesAsync();
            await Descrivi(esito, cmd, entra, esito.Uscito.Ruolo);

            return esito;
        }

        public async Task<EsitoPersonaDTO> Handle(AnnullaPersonaCommand cmd)
        {
            var turno = await TurnoModificabile(cmd);

            var daTogliere = cmd.Entrato == null ? null : await PersonaNelTurno(turno, cmd.Entrato.Value);
            Dipendente daRimettere = null;
            if (cmd.Uscito != null)
                daRimettere = await PersonaCheEntra(cmd, turno, cmd.Uscito.DipendenteId, cmd.Uscito.Ruolo);

            // Togliere chi era appena entrato non tocca le richieste: non ne ha create.
            if (daTogliere != null)
                _dbContext.AssegnazioniPersone.Remove(daTogliere);

            if (daRimettere != null)
                _dbContext.AssegnazioniPersone.Add(new AssegnazionePersona
                {
                    AssegnazioneTeamId = turno.Id,
                    DipendenteId = daRimettere.Id,
                    Ruolo = cmd.Uscito.Ruolo,
                    NonSvolto = cmd.Uscito.NonSvolto
                });
            await _dbContext.SaveChangesAsync();

            if (daRimettere != null)
                await RipristinaRichieste(cmd, turno, daRimettere.Id);

            return new EsitoPersonaDTO();
        }

        // Il turno su cui agire: lo slot si deve poter modificare e avere ancora il team che si vede.
        private async Task<AssegnazioneTeam> TurnoModificabile(ComandoPersona cmd) =>
            await SlotModificabile(cmd)
            ?? throw new OperazioneNonConsentitaException("Nello slot non c'è un team.");

        private Task<AssegnazionePersona> PersonaNelTurno(AssegnazioneTeam turno, Guid dipendenteId)
        {
            var persona = turno.Persone.SingleOrDefault(p => p.DipendenteId == dipendenteId)
                ?? throw new OperazioneNonConsentitaException("La persona non è più nello slot: ricarica la pagina.");

            return Task.FromResult(persona);
        }

        // I blocchi veri: un ruolo per slot e mai due siti nello stesso slot.
        // Competenze, patente mancante e contratto scaduto sono avvisi e non fermano.
        private async Task<Dipendente> PersonaCheEntra(ComandoSlot cmd, AssegnazioneTeam turno, Guid dipendenteId, Ruolo ruolo)
        {
            if (!Enum.IsDefined(ruolo))
                throw new OperazioneNonConsentitaException("Il ruolo non esiste.");

            var dipendente = await _dbContext.Dipendenti
                .Include(d => d.Utente)
                .Include(d => d.Ruoli)
                .Include(d => d.Patenti)
                .SingleOrDefaultAsync(d => d.Id == dipendenteId)
                ?? throw new OperazioneNonConsentitaException("La persona non esiste più.");
            var nome = $"{dipendente.Utente.Nome} {dipendente.Utente.Cognome}";

            if (turno.Persone.Any(p => p.DipendenteId == dipendenteId))
                throw new OperazioneNonConsentitaException($"{nome} è già nello slot.");

            var occupati = await OccupatiAltrove(cmd.BarcaId, cmd.Data, cmd.Slot);
            if (occupati.TryGetValue(dipendenteId, out var sito))
                throw new OperazioneNonConsentitaException($"{nome} in questo slot lavora su {sito}.");

            return dipendente;
        }

        // Le richieste si scollegano prima di cancellare l'assegnazione, altrimenti non si ritrovano più.
        private async Task Togli(EsitoPersonaDTO esito, ComandoPersona cmd, AssegnazioneTeam turno, AssegnazionePersona persona)
        {
            esito.RichiestaIds = await _richieste.Handle(new AnnullaRichiesteSlotCommand
            {
                BarcaId = cmd.BarcaId,
                Data = cmd.Data,
                Slot = cmd.Slot,
                TeamRichiedenteId = turno.TeamId,
                DipendenteId = persona.DipendenteId
            });
            esito.Uscito = new PersonaSalvataDTO
            {
                DipendenteId = persona.DipendenteId,
                Ruolo = persona.Ruolo,
                NonSvolto = persona.NonSvolto
            };
            esito.NomeUscito = await _dbContext.Dipendenti
                .Where(d => d.Id == persona.DipendenteId)
                .Select(d => d.Utente.Nome + " " + d.Utente.Cognome)
                .SingleAsync();

            _dbContext.AssegnazioniPersone.Remove(persona);
        }

        // Gli id arrivano da fuori: si ripristinano solo quelli di questo slot, team e persona.
        private async Task RipristinaRichieste(AnnullaPersonaCommand cmd, AssegnazioneTeam turno, Guid dipendenteId)
        {
            var ids = await _dbContext.Richieste
                .Where(r => cmd.RichiestaIds.Contains(r.Id)
                    && r.BarcaId == cmd.BarcaId
                    && r.Data == cmd.Data
                    && r.Slot == cmd.Slot
                    && r.TeamRichiedenteId == turno.TeamId
                    && r.DipendenteId == dipendenteId)
                .Select(r => r.Id)
                .ToListAsync();

            await _richieste.Handle(new RipristinaRichiesteSlotCommand { RichiestaIds = ids, Istante = cmd.Istante });
        }

        private async Task Descrivi(EsitoPersonaDTO esito, ComandoPersona cmd, Dipendente entrato, Ruolo ruolo)
        {
            esito.Entrato = entrato.Id;
            esito.NomeEntrato = $"{entrato.Utente.Nome} {entrato.Utente.Cognome}";
            var anomalie = new[] { entrato.AnomaliaDiCompetenza(ruolo), entrato.AnomaliaDiRuolo(ruolo) }
                .Where(a => a != null)
                .ToList();
            esito.AnomaliaDiRuolo = anomalie.Count > 0 ? string.Join(" · ", anomalie) : null;

            var valutazione = await _validazione.Query(new ValutaTurnoQuery
            {
                DipendenteId = entrato.Id,
                Data = cmd.Data,
                Slot = cmd.Slot,
                Istante = cmd.Istante
            });
            esito.Avvisi = valutazione.Avvisi.Select(a => a.Testo).ToList();
        }
    }
}
