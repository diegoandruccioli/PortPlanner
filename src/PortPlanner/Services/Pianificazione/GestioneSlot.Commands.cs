using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Pianificazione
{
    // I comandi della 2.1 cambiano le persone di un turno: il team e la sua origine restano quelli.
    public abstract class ComandoPersona : ComandoSlot
    {
        // Per il capogruppo: si fanno entrare e uscire solo le persone di questo team. Lo decide il server.
        public Guid? SoloDelTeam { get; set; }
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

        // Gli avvisi mandati ai capigruppo quando è entrato, vincoli violati compresi: l'Annulla li toglie.
        public List<Guid> AvvisiIds { get; set; } = new();

        public List<Guid> NotificaIds { get; set; } = new();
    }

    public class EsitoPersonaDTO
    {
        // Quanto basta per annullare.
        public Guid? Entrato { get; set; }
        public PersonaSalvataDTO Uscito { get; set; }
        public List<Guid> RichiestaIds { get; set; } = new();
        public List<Guid> AvvisiIds { get; set; } = new();
        public List<Guid> NotificaIds { get; set; } = new();
        public Dictionary<Guid, List<Guid>> NotifichePerDipendente { get; set; } = new();

        // Chi è stato avvisato, come "R. Costa (Team 5)", ognuno una volta sola.
        public List<string> CapigruppoAvvisati { get; set; } = new();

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
            using var operazione = await _mutationGate.EntraAsync();
            var turno = await TurnoModificabile(cmd);
            var entra = await PersonaCheEntra(cmd, turno, cmd.DipendenteId, cmd.Ruolo);

            var esito = new EsitoPersonaDTO();
            _dbContext.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                AssegnazioneTeamId = turno.Id,
                DipendenteId = entra.Id,
                Ruolo = cmd.Ruolo
            });
            await AvvisaCapigruppi(esito, cmd, turno, entra);
            await AvvisaVincolo(esito, cmd, entra);
            var notificaNuovoTurno = await NotificaNuovoTurno(cmd, entra.Id);
            NotificheService.RegistraNotifica(esito.NotificaIds, esito.NotifichePerDipendente,
                entra.Id, notificaNuovoTurno.Id);
            await SalvaSlot(cmd);

            await Descrivi(esito, cmd, entra, cmd.Ruolo);

            return esito;
        }

        public async Task<EsitoPersonaDTO> Handle(RimuoviPersonaCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            var turno = await TurnoModificabile(cmd);
            var esce = await PersonaNelTurno(cmd, turno, cmd.DipendenteId);

            var esito = new EsitoPersonaDTO();
            await Togli(esito, cmd, turno, esce);
            await SalvaSlot(cmd);

            return esito;
        }

        public async Task<EsitoPersonaDTO> Handle(SostituisciPersonaCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            var turno = await TurnoModificabile(cmd);
            var esce = await PersonaNelTurno(cmd, turno, cmd.EsceId);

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
            await AvvisaCapigruppi(esito, cmd, turno, entra);
            await AvvisaVincolo(esito, cmd, entra);
            var notificaNuovoTurno = await NotificaNuovoTurno(cmd, entra.Id);
            NotificheService.RegistraNotifica(esito.NotificaIds, esito.NotifichePerDipendente,
                entra.Id, notificaNuovoTurno.Id);
            await SalvaSlot(cmd);
            await Descrivi(esito, cmd, entra, esito.Uscito.Ruolo);

            return esito;
        }

        public async Task<EsitoPersonaDTO> Handle(AnnullaPersonaCommand cmd)
        {
            using var operazione = await _mutationGate.EntraAsync();
            var turno = await TurnoModificabile(cmd);
            var esito = new EsitoPersonaDTO();

            var daTogliere = cmd.Entrato == null ? null : await PersonaNelTurno(cmd, turno, cmd.Entrato.Value);
            Dipendente daRimettere = null;
            if (cmd.Uscito != null)
                daRimettere = await PersonaCheEntra(cmd, turno, cmd.Uscito.DipendenteId, cmd.Uscito.Ruolo);

            // L'Undo non annulla richieste pendenti sopraggiunte, ma conserva ogni collegamento storico.
            if (daTogliere != null)
            {
                await _dbContext.ScollegaRichiesteDaAssegnazioni(new[] { daTogliere });
                _dbContext.AssegnazioniPersone.Remove(daTogliere);
            }

            if (daTogliere != null && cmd.AvvisiIds?.Count > 0)
                await TogliAvvisi(cmd.AvvisiIds, turno.TeamId, daTogliere.DipendenteId);

            if (daRimettere != null)
                _dbContext.AssegnazioniPersone.Add(new AssegnazionePersona
                {
                    AssegnazioneTeamId = turno.Id,
                    DipendenteId = daRimettere.Id,
                    Ruolo = cmd.Uscito.Ruolo,
                    NonSvolto = cmd.Uscito.NonSvolto
                });
            var notificheModificate = await NotificheService.PreparaAnnullamentoTurni(
                _dbContext, cmd.NotificaIds, new[] { cmd.Entrato, cmd.Uscito?.DipendenteId }
                    .Where(id => id.HasValue).Select(id => id.Value).ToList(),
                cmd.Data, cmd.Slot, await NomeBarca(cmd.BarcaId), await NomeSito(cmd.BarcaId), cmd.Istante);
            await SalvaSlot(cmd, daTogliere != null || daRimettere != null || notificheModificate.Count > 0);
            foreach (var notifica in notificheModificate)
                NotificheService.RegistraNotifica(esito.NotificaIds, esito.NotifichePerDipendente,
                    notifica.DipendenteId, notifica.Id);

            if (daRimettere != null)
                await RipristinaRichieste(cmd, turno.TeamId, cmd.RichiestaIds ?? new List<Guid>(), daRimettere.Id);

            return esito;
        }

        // Gli id arrivano da fuori: si tolgono solo gli avvisi di questo tipo, destinati ai capigruppo dei due team.
        private async Task TogliAvvisi(List<Guid> avvisiIds, Guid teamDelTurno, Guid entratoId)
        {
            var teamDiOrigine = await _dbContext.Dipendenti
                .Where(d => d.Id == entratoId)
                .Select(d => d.TeamId)
                .SingleAsync();
            var capigruppo = await _dbContext.Team
                .Where(t => t.Id == teamDelTurno || t.Id == teamDiOrigine)
                .Select(t => t.CapogruppoId)
                .ToListAsync();

            _dbContext.Avvisi.RemoveRange(await _dbContext.Avvisi
                .Where(a => avvisiIds.Contains(a.Id)
                    && (a.Tipo == TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot
                        || a.Tipo == TipoAvvisoInformativo.VincoloContrattualeViolato)
                    && capigruppo.Contains(a.CapogruppoId))
                .ToListAsync());
        }

        // Il turno su cui agire: lo slot si deve poter modificare e avere ancora il team che si vede.
        private async Task<AssegnazioneTeam> TurnoModificabile(ComandoPersona cmd) =>
            await SlotModificabile(cmd)
            ?? throw new OperazioneNonConsentitaException("Nello slot non c'è un team.");

        private async Task<AssegnazionePersona> PersonaNelTurno(ComandoPersona cmd, AssegnazioneTeam turno, Guid dipendenteId)
        {
            var persona = turno.Persone.SingleOrDefault(p => p.DipendenteId == dipendenteId)
                ?? throw new OperazioneNonConsentitaException("La persona non è più nello slot: ricarica la pagina.");

            await VerificaDelTeam(cmd, dipendenteId);

            return persona;
        }

        private async Task VerificaDelTeam(ComandoPersona cmd, Guid dipendenteId)
        {
            if (cmd.SoloDelTeam != null
                && !await DipendentiDelTeam(cmd.SoloDelTeam).AnyAsync(d => d.Id == dipendenteId))
                throw new OperazioneNonConsentitaException("Puoi gestire solo le persone del tuo team.");
        }

        private IQueryable<Dipendente> DipendentiDelTeam(Guid? teamId) =>
            teamId.HasValue ? _dbContext.Dipendenti.Where(d => d.TeamId == teamId) : _dbContext.Dipendenti;

        // I blocchi veri: un ruolo per slot e mai due siti nello stesso slot.
        // Competenze, patente mancante e contratto scaduto sono avvisi e non fermano.
        private async Task<Dipendente> PersonaCheEntra(ComandoPersona cmd, AssegnazioneTeam turno, Guid dipendenteId, Ruolo ruolo)
        {
            if (!Enum.IsDefined(ruolo))
                throw new OperazioneNonConsentitaException("Il ruolo non esiste.");

            var dipendente = await _dbContext.Dipendenti
                .Include(d => d.Utente)
                .Include(d => d.Ruoli)
                .Include(d => d.Patenti)
                .SingleOrDefaultAsync(d => d.Id == dipendenteId)
                ?? throw new OperazioneNonConsentitaException("La persona non esiste più.");
            await VerificaDelTeam(cmd, dipendenteId);
            var nome = dipendente.Utente.NomeCompleto;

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
            esito.RichiestaIds = await AnnullaRichieste(cmd, turno.TeamId, persona.DipendenteId);
            esito.Uscito = new PersonaSalvataDTO
            {
                DipendenteId = persona.DipendenteId,
                Ruolo = persona.Ruolo,
                NonSvolto = persona.NonSvolto
            };
            esito.NomeUscito = await _dbContext.Dipendenti
                .Where(d => d.Id == persona.DipendenteId)
                .Select(d => d.Utente.NomeCompleto)
                .SingleAsync();

            var notifica = NotificheService.PreparaTurnoRimosso(persona.DipendenteId, cmd.Data, cmd.Slot,
                await NomeBarca(cmd.BarcaId), await NomeSito(cmd.BarcaId), cmd.Istante);
            _dbContext.Notifiche.Add(notifica);
            NotificheService.RegistraNotifica(esito.NotificaIds, esito.NotifichePerDipendente,
                persona.DipendenteId, notifica.Id);

            await _dbContext.ScollegaRichiesteDaAssegnazioni(new[] { persona });
            _dbContext.AssegnazioniPersone.Remove(persona);
        }

        // Chi entra da un altro team lavora per quello slot con il team che lo riceve: i due capigruppo lo vengono a
        // sapere. Chi è senza team non ha un capogruppo da avvisare. Gli avvisi si salvano con l'assegnazione, così un
        // comando rifiutato non ne lascia.
        private async Task AvvisaCapigruppi(EsitoPersonaDTO esito, ComandoSlot cmd, AssegnazioneTeam turno, Dipendente entra)
        {
            if (entra.TeamId == null || entra.TeamId == turno.TeamId)
                return;

            var team = await _dbContext.Team
                .Include(t => t.Capogruppo).ThenInclude(c => c.Utente)
                .Where(t => (t.Id == entra.TeamId || t.Id == turno.TeamId) && t.DataArchiviazione == null)
                .ToDictionaryAsync(t => t.Id);
            if (!team.TryGetValue(entra.TeamId.Value, out var origine) || !team.TryGetValue(turno.TeamId, out var ricevente))
                return;

            var barca = await _dbContext.Barche.Include(b => b.Sito).SingleAsync(b => b.Id == cmd.BarcaId);
            var dettaglio = $"{cmd.Data:dd/MM/yyyy} · {cmd.Slot.OraInizio()}–{cmd.Slot.OraFine()} · {barca.Nome} · {barca.Sito.Nome}.";
            var nome = entra.Utente.NomeCompleto;

            var avvisi = new[]
            {
                (Destinatario: ricevente, Titolo: $"{nome} ({origine.Nome}) lavora con il tuo team"),
                (Destinatario: origine, Titolo: $"{nome} lavora con il {ricevente.Nome}")
            };
            foreach (var avviso in avvisi)
            {
                var nuovo = AvvisiService.Prepara(new CreaAvvisoCommand
                {
                    CapogruppoId = avviso.Destinatario.CapogruppoId.Value,
                    Tipo = TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot,
                    Titolo = avviso.Titolo,
                    Dettaglio = dettaglio,
                    Mittente = cmd.Mittente,
                    Data = cmd.Istante
                });
                _dbContext.Avvisi.Add(nuovo);
                esito.AvvisiIds.Add(nuovo.Id);
                esito.CapigruppoAvvisati.Add($"{avviso.Destinatario.Capogruppo.Utente.NomeBreve} ({avviso.Destinatario.Nome})");
            }
        }

        private async Task Descrivi(EsitoPersonaDTO esito, ComandoPersona cmd, Dipendente entrato, Ruolo ruolo)
        {
            esito.Entrato = entrato.Id;
            esito.NomeEntrato = entrato.Utente.NomeCompleto;
            esito.AnomaliaDiRuolo = entrato.AnomaliaDiAssegnazione(ruolo);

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
