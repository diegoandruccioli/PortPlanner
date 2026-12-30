using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Pianificazione
{
    // Lo slot di una barca su cui agisce un comando della pagina 2.0.
    public abstract class ComandoSlot
    {
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }

        // Il team che chi comanda vede nello slot, vuoto se lo vede libero. Se nel frattempo è cambiato
        // il comando viene rifiutato, così non si sostituisce o toglie qualcosa che non si è visto.
        public Guid? TeamAttualeId { get; set; }

        // La data di oggi: i giorni precedenti non si modificano.
        public DateOnly Oggi { get; set; }

        // Serve per le richieste, che valgono solo finché lo slot non è iniziato.
        public DateTimeOffset Istante { get; set; }

        public string Mittente { get; set; }
    }

    // Mette un team nello slot; se ce n'è già un altro lo sostituisce.
    public class AssegnaTeamCommand : ComandoSlot
    {
        public Guid TeamId { get; set; }
    }

    public class RimuoviTeamCommand : ComandoSlot
    {
    }

    // Segna lo slot della barca come non lavorativo. Un turno scelto dal capogruppo viene tolto,
    // uno inserito dal supervisore resta.
    public class BloccaSlotCommand : ComandoSlot
    {
    }

    public class SbloccaSlotCommand : ComandoSlot
    {
    }

    // Rimette lo slot com'era prima di un'azione: è l'"Annulla" del toast.
    public class RipristinaSlotCommand : ComandoSlot
    {
        // Vuoto se prima lo slot era libero.
        public TurnoSalvatoDTO Precedente { get; set; }

        // Com'era il blocco dello slot; se non si indica, il blocco non si tocca.
        public bool? NonLavorativo { get; set; }

        // Le richieste toccate dall'azione che si annulla.
        public List<Guid> RichiestaIds { get; set; } = new();

        // Gli avvisi di vincolo creati dall'azione che si annulla.
        public List<Guid> AvvisiIds { get; set; } = new();

        public List<Guid> NotificaIds { get; set; } = new();
    }

    // La fotografia di un turno, quanto basta per ricrearlo.
    public class TurnoSalvatoDTO
    {
        public Guid TeamId { get; set; }
        public OrigineAssegnazione Origine { get; set; }
        public List<PersonaSalvataDTO> Persone { get; set; } = new();
    }

    public class PersonaSalvataDTO
    {
        public Guid DipendenteId { get; set; }
        public Ruolo Ruolo { get; set; }
        public bool NonSvolto { get; set; }
        public DateTimeOffset? AssegnatoIl { get; set; }
    }

    public class EsitoSlotDTO
    {
        // Com'era lo slot prima del comando, vuoto se era libero.
        public TurnoSalvatoDTO Precedente { get; set; }

        // Se lo slot era segnato non lavorativo prima del comando.
        public bool EraNonLavorativo { get; set; }

        // Le persone che sono nello slot dopo il comando.
        public int NumeroPersone { get; set; }

        // Chi non è entrato nello slot e perché, già pronto da mostrare.
        public List<string> Esclusi { get; set; } = new();

        // Le richieste annullate o scollegate perché il turno è stato tolto: servono per "Annulla".
        public List<Guid> RichiestaIds { get; set; } = new();

        // Gli avvisi di vincolo mandati ai capigruppo, uno per persona: l'"Annulla" li ritira.
        public List<Guid> AvvisiIds { get; set; } = new();

        public List<Guid> NotificaIds { get; set; } = new();
        public Dictionary<Guid, List<Guid>> NotifichePerDipendente { get; set; } = new();

        // Chi li ha ricevuti, come "R. Costa (Team 5)", ognuno una volta sola.
        public List<string> CapigruppoAvvisati { get; set; } = new();
    }

    public partial class PianificazioneService
    {
        // Entrano nello slot i membri del team con il ruolo principale. Restano fuori chi lavora nello stesso
        // slot su un altro sito (blocco vero), chi ha il contratto scaduto o non iniziato e chi è assente:
        // questi ultimi si possono aggiungere a mano dalla gestione dello slot. La riga di blocco non si tocca.
        public async Task<EsitoSlotDTO> Handle(AssegnaTeamCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var attuale = await SlotModificabile(cmd);

            if (cmd.TeamAttualeId == cmd.TeamId)
                throw new OperazioneNonConsentitaException("Il team è già in questo slot.");

            var team = await _dbContext.Team
                .Include(t => t.Membri).ThenInclude(m => m.Utente)
                .SingleOrDefaultAsync(t => t.Id == cmd.TeamId && t.DataArchiviazione == null);
            if (team == null)
                throw new OperazioneNonConsentitaException("Il team non esiste più.");

            var (persone, esclusi) = await MembriPerSlot(cmd, team);

            var precedente = Fotografia(attuale);
            var richieste = await AnnullaRichieste(cmd, attuale);
            var entrati = persone.Select(p => p.DipendenteId).ToHashSet();
            var giaNelloSlot = attuale?.Persone.ToDictionary(p => p.DipendenteId);
            var notifiche = await PreparaNotificheTurnoRimosso(cmd, attuale, entrati);
            foreach (var persona in persone)
            {
                if (giaNelloSlot != null && giaNelloSlot.TryGetValue(persona.DipendenteId, out var presente))
                {
                    persona.AssegnatoIl = presente.AssegnatoIl;
                    continue;
                }

                persona.AssegnatoIl = cmd.Istante;
                notifiche.Add(await NotificaNuovoTurno(cmd, persona.DipendenteId, cmd.TeamId, team));
            }
            await Sostituisci(cmd, attuale, new TurnoSalvatoDTO
            {
                TeamId = team.Id,
                Origine = OrigineAssegnazione.Supervisore,
                Persone = persone
            });

            var avvisiIds = new List<Guid>();
            var avvisati = new List<string>();
            foreach (var membro in team.Membri.Where(m => entrati.Contains(m.Id)))
            {
                if (await PreparaAvvisoDiVincolo(cmd, membro) is not { } avviso)
                    continue;

                avvisiIds.Add(avviso.Id);
                if (!avvisati.Contains(avviso.Capogruppo))
                    avvisati.Add(avviso.Capogruppo);
            }

            await SalvaSlot(cmd);

            var esito = new EsitoSlotDTO
            {
                AvvisiIds = avvisiIds,
                CapigruppoAvvisati = avvisati,
                Precedente = precedente,
                EraNonLavorativo = await Blocco(cmd) != null,
                NumeroPersone = persone.Count,
                Esclusi = esclusi,
                RichiestaIds = richieste
            };
            RegistraNotifiche(esito, notifiche);
            await AvvisaGestore(cmd.BarcaId, cmd.Istante, TipoAvvisoInformativo.TeamInseritoInBarcaGestita,
                "Team inserito in barca gestita",
                $"Il team {team.Nome} è stato inserito nello slot {cmd.Slot.OraInizio():00}:00–{cmd.Slot.OraFine():00}:00 del {cmd.Data:dd/MM/yyyy}.",
                cmd.Mittente, cmd.TeamId);
            return esito;
        }

        private async Task<(List<PersonaSalvataDTO> Persone, List<string> Esclusi)> MembriPerSlot(ComandoSlot cmd, Team team)
        {
            var occupati = await OccupatiAltrove(cmd.BarcaId, cmd.Data, cmd.Slot);
            var assenti = await Assenti(cmd.Data);
            var persone = new List<PersonaSalvataDTO>();
            var esclusi = new List<string>();

            foreach (var membro in team.Membri.OrderBy(m => m.Utente.Cognome).ThenBy(m => m.Utente.Nome))
            {
                var nome = membro.Utente.NomeCompleto;

                if (occupati.TryGetValue(membro.Id, out var sito))
                    esclusi.Add($"{nome}: occupato su {sito}");
                else if (membro.ContrattoScadutoAl(cmd.Data))
                    esclusi.Add($"{nome}: contratto scaduto");
                else if (membro.ContrattoNonIniziatoAl(cmd.Data))
                    esclusi.Add($"{nome}: contratto non ancora iniziato");
                else if (assenti.TryGetValue(membro.Id, out var assenza))
                    esclusi.Add($"{nome}: in {assenza.Tipo.ToString().ToLowerInvariant()}");
                else
                    persone.Add(new PersonaSalvataDTO { DipendenteId = membro.Id, Ruolo = membro.RuoloPrincipale });
            }

            return (persone, esclusi);
        }

        public async Task<EsitoSlotDTO> Handle(RimuoviTeamCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var attuale = await SlotModificabile(cmd);
            if (attuale == null)
                throw new OperazioneNonConsentitaException("Lo slot è già libero.");

            var precedente = Fotografia(attuale);
            var richieste = await AnnullaRichieste(cmd, attuale);
            var notifiche = await PreparaNotificheTurnoRimosso(cmd, attuale);
            await Sostituisci(cmd, attuale, null);
            await SalvaSlot(cmd);

            var esito = new EsitoSlotDTO
            {
                Precedente = precedente,
                EraNonLavorativo = await Blocco(cmd) != null,
                RichiestaIds = richieste
            };
            RegistraNotifiche(esito, notifiche);
            return esito;
        }

        public async Task<EsitoSlotDTO> Handle(BloccaSlotCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var attuale = await SlotModificabile(cmd);
            if (await Blocco(cmd) != null)
                throw new OperazioneNonConsentitaException("Lo slot è già non lavorativo.");

            var precedente = Fotografia(attuale);
            var personeRimaste = attuale?.Persone.Count ?? 0;
            var toglie = attuale?.Origine == OrigineAssegnazione.Capogruppo;
            var richieste = toglie ? await AnnullaRichieste(cmd, attuale) : new List<Guid>();
            var notifiche = toglie ? await PreparaNotificheTurnoRimosso(cmd, attuale) : new List<Notifica>();
            _dbContext.SlotNonLavorativi.Add(new SlotNonLavorativo { BarcaId = cmd.BarcaId, Data = cmd.Data, Slot = cmd.Slot });

            if (toglie)
            {
                await Sostituisci(cmd, attuale, null);
                personeRimaste = 0;
            }

            await SalvaSlot(cmd);

            var esito = new EsitoSlotDTO
            {
                Precedente = precedente,
                EraNonLavorativo = false,
                NumeroPersone = personeRimaste,
                RichiestaIds = richieste
            };
            RegistraNotifiche(esito, notifiche);
            await AvvisaGestore(cmd.BarcaId, cmd.Istante, TipoAvvisoInformativo.SlotSegnatoNonLavorativo,
                "Slot segnato non lavorativo",
                $"Lo slot {cmd.Slot.OraInizio():00}:00–{cmd.Slot.OraFine():00}:00 del {cmd.Data:dd/MM/yyyy} è stato segnato non lavorativo.",
                cmd.Mittente);
            return esito;
        }

        public async Task<EsitoSlotDTO> Handle(SbloccaSlotCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var attuale = await SlotModificabile(cmd);
            var blocco = await Blocco(cmd);
            if (blocco == null)
                throw new OperazioneNonConsentitaException("Lo slot è già lavorabile.");

            _dbContext.SlotNonLavorativi.Remove(blocco);
            await SalvaSlot(cmd);

            return new EsitoSlotDTO
            {
                Precedente = Fotografia(attuale),
                EraNonLavorativo = true,
                NumeroPersone = attuale?.Persone.Count ?? 0
            };
        }

        // La fotografia arriva da fuori, quindi le regole si ricontrollano: chi nel frattempo è finito
        // su un altro sito non rientra.
        public async Task<EsitoSlotDTO> Handle(RipristinaSlotCommand cmd)
        {
            VerificaFotografia(cmd.Precedente);

            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var attuale = await SlotModificabile(cmd);
            var precedente = Fotografia(attuale);
            var esclusi = new List<string>();
            TurnoSalvatoDTO turno = null;

            if (cmd.Precedente != null)
            {
                if (!await _dbContext.Team.AnyAsync(t => t.Id == cmd.Precedente.TeamId && t.DataArchiviazione == null))
                    throw new OperazioneNonConsentitaException("Il team non esiste più.");

                var ids = cmd.Precedente.Persone.Select(p => p.DipendenteId).ToList();
                var nomi = await _dbContext.Dipendenti
                    .Where(d => ids.Contains(d.Id))
                    .Select(d => new { d.Id, Nome = d.Utente.NomeCompleto })
                    .ToDictionaryAsync(d => d.Id, d => d.Nome);
                var occupati = await OccupatiAltrove(cmd.BarcaId, cmd.Data, cmd.Slot);

                turno = new TurnoSalvatoDTO { TeamId = cmd.Precedente.TeamId, Origine = cmd.Precedente.Origine };

                // Un lavoratore fa un solo ruolo per slot, quindi ognuno entra una volta.
                foreach (var persona in cmd.Precedente.Persone.DistinctBy(p => p.DipendenteId))
                {
                    if (!nomi.TryGetValue(persona.DipendenteId, out var nome))
                        continue;

                    if (occupati.TryGetValue(persona.DipendenteId, out var sito))
                        esclusi.Add($"{nome}: occupato su {sito}");
                    else
                        turno.Persone.Add(persona);
                }
            }

            // Se il turno resta identico non si ricrea: le richieste collegate alle sue persone restano com'erano.
            var invariato = StessoTurno(attuale, turno);
            var scollegate = invariato ? new List<Guid>() : await AnnullaRichieste(cmd, attuale);

            var blocco = await Blocco(cmd);
            var eraNonLavorativo = blocco != null;

            if (cmd.NonLavorativo == true && blocco == null)
                _dbContext.SlotNonLavorativi.Add(new SlotNonLavorativo { BarcaId = cmd.BarcaId, Data = cmd.Data, Slot = cmd.Slot });
            else if (cmd.NonLavorativo == false && blocco != null)
                _dbContext.SlotNonLavorativi.Remove(blocco);

            if (attuale != null && cmd.AvvisiIds?.Count > 0)
                await TogliAvvisiDiVincolo(cmd.AvvisiIds, attuale.Persone.Select(p => p.DipendenteId).ToList());

            // Le notifiche da annullare riguardano chi esce dallo slot e chi vi rientra.
            var destinatariAnnullamento = (cmd.Precedente?.Persone.Select(p => p.DipendenteId) ?? Enumerable.Empty<Guid>())
                .Concat(attuale?.Persone.Select(p => p.DipendenteId) ?? Enumerable.Empty<Guid>())
                .Distinct().ToList();
            if (!invariato)
                await Sostituisci(cmd, attuale, turno);
            var modificaSlot = !invariato || (cmd.NonLavorativo.HasValue && cmd.NonLavorativo.Value != eraNonLavorativo);
            var notificheModificate = await NotificheService.PreparaAnnullamentoTurni(
                _dbContext, cmd.NotificaIds, destinatariAnnullamento,
                cmd.Data, cmd.Slot, await NomeBarca(cmd.BarcaId), await NomeSito(cmd.BarcaId), cmd.Istante);
            await SalvaSlot(cmd, modificaSlot);

            if (turno != null)
            {
                // Se torna lo stesso team, anche ciò che si è appena scollegato va ricollegato.
                var richieste = cmd.RichiestaIds ?? new List<Guid>();
                var daRipristinare = attuale?.TeamId == turno.TeamId ? richieste.Concat(scollegate) : richieste;
                await RipristinaRichieste(cmd, turno.TeamId, daRipristinare.ToList());
            }

            var esito = new EsitoSlotDTO
            {
                Precedente = precedente,
                EraNonLavorativo = eraNonLavorativo,
                NumeroPersone = turno?.Persone.Count ?? 0,
                Esclusi = esclusi
            };
            RegistraNotifiche(esito, notificheModificate);
            return esito;
        }

        // La fotografia torna dal browser: un valore inesistente finirebbe salvato, un elenco mancante darebbe errore.
        private static void VerificaFotografia(TurnoSalvatoDTO foto)
        {
            if (foto == null)
                return;

            if (!Enum.IsDefined(foto.Origine) || foto.Persone == null
                || foto.Persone.Any(p => p == null || !Enum.IsDefined(p.Ruolo)))
                throw new OperazioneNonConsentitaException("I dati da ripristinare non sono validi: ricarica la pagina.");
        }

        private Task SalvaSlot(ComandoSlot cmd, bool modificaSlot = true) => modificaSlot
            ? TeamMutationGate.Shared.SalvaSlot(_dbContext, new ChiaveSlot(cmd.BarcaId, cmd.Data, cmd.Slot))
            : _dbContext.SaveChangesAsync();

        // Chi resta nello slot (per esempio perché è anche nel team che entra) non perde il turno e non si avvisa.
        private async Task<List<Notifica>> PreparaNotificheTurnoRimosso(ComandoSlot cmd, AssegnazioneTeam turno,
            IReadOnlySet<Guid> restano = null)
        {
            var persone = turno?.Persone.Where(p => restano == null || !restano.Contains(p.DipendenteId)).ToList();
            if (persone == null || persone.Count == 0)
                return new List<Notifica>();

            var info = await _dbContext.Barche
                .Where(b => b.Id == cmd.BarcaId)
                .Select(b => new { b.Nome, Sito = b.Sito.Nome })
                .SingleAsync();
            var notifiche = persone.Select(persona =>
                NotificheService.PreparaTurnoRimosso(persona.DipendenteId, cmd.Data, cmd.Slot,
                    info.Nome, info.Sito, cmd.Istante)).ToList();
            _dbContext.Notifiche.AddRange(notifiche);
            return notifiche;
        }

        // «Nuovo turno assegnato» a chi entra in uno slot: si salva con l'assegnazione; chi chiama la registra per l'annullamento.
        private async Task<Notifica> NotificaNuovoTurno(ComandoSlot cmd, Guid dipendenteId, Guid? teamPersonaId, Team teamSlot)
        {
            var info = await InfoBarca(cmd.BarcaId);
            var notifica = NotificheService.PreparaNuovoTurno(dipendenteId, cmd.BarcaId, cmd.Data, cmd.Slot,
                info.Nome, info.Sito, cmd.Istante, NotificheService.AltroTeam(teamPersonaId, teamSlot));
            _dbContext.Notifiche.Add(notifica);
            return notifica;
        }

        private async Task<(string Nome, string Sito)> InfoBarca(Guid barcaId)
        {
            var info = await _dbContext.Barche
                .Where(b => b.Id == barcaId)
                .Select(b => new { b.Nome, Sito = b.Sito.Nome })
                .SingleAsync();
            return (info.Nome, info.Sito);
        }

        private static void RegistraNotifiche(EsitoSlotDTO esito, IEnumerable<Notifica> notifiche)
        {
            foreach (var notifica in notifiche)
                NotificheService.RegistraNotifica(esito.NotificaIds, esito.NotifichePerDipendente,
                    notifica.DipendenteId, notifica.Id);
        }

        private Task<string> NomeBarca(Guid barcaId) =>
            _dbContext.Barche.Where(b => b.Id == barcaId).Select(b => b.Nome).SingleAsync();

        private Task<string> NomeSito(Guid barcaId) =>
            _dbContext.Barche.Where(b => b.Id == barcaId).Select(b => b.Sito.Nome).SingleAsync();

        // Le richieste di un team su questo slot, o di una sua persona sola: le pendenti si annullano, le
        // accettate si scollegano. Va fatto prima di cancellare le assegnazioni, altrimenti non si ritrovano più.
        private Task<List<Guid>> AnnullaRichieste(ComandoSlot cmd, Guid teamId, Guid? dipendenteId = null, bool salva = true) =>
            Richiesta.AnnullaPerSlot(_dbContext, new AnnullaRichiesteSlotCommand
            {
                BarcaId = cmd.BarcaId,
                Data = cmd.Data,
                Slot = cmd.Slot,
                TeamRichiedenteId = teamId,
                DipendenteId = dipendenteId
            }, salva);

        private async Task<List<Guid>> AnnullaRichieste(ComandoSlot cmd, AssegnazioneTeam turno) =>
            turno == null ? new List<Guid>() : await AnnullaRichieste(cmd, turno.TeamId);

        // Gli id arrivano da fuori: si ripristinano solo quelli di questo slot, team ed eventuale persona.
        private async Task RipristinaRichieste(ComandoSlot cmd, Guid teamId, List<Guid> richiestaIds, Guid? dipendenteId = null)
        {
            var ids = await _dbContext.Richieste
                .Where(r => richiestaIds.Contains(r.Id)
                    && r.BarcaId == cmd.BarcaId
                    && r.Data == cmd.Data
                    && r.Slot == cmd.Slot
                    && r.TeamRichiedenteId == teamId
                    && (dipendenteId == null || r.DipendenteId == dipendenteId))
                .Select(r => r.Id)
                .ToListAsync();

            await Richiesta.RipristinaPerSlot(_dbContext, new RipristinaRichiesteSlotCommand { RichiestaIds = ids, Istante = cmd.Istante }, null);
        }

        private static bool StessoTurno(AssegnazioneTeam attuale, TurnoSalvatoDTO nuovo)
        {
            if (attuale == null || nuovo == null)
                return attuale == null && nuovo == null;

            return attuale.TeamId == nuovo.TeamId
                && attuale.Origine == nuovo.Origine
                && attuale.Persone.Select(p => (p.DipendenteId, p.Ruolo, p.NonSvolto)).ToHashSet()
                    .SetEquals(nuovo.Persone.Select(p => (p.DipendenteId, p.Ruolo, p.NonSvolto)));
        }

        // Controlla barca, giorno e che lo slot sia come lo vede chi comanda; restituisce il turno presente.
        private async Task<AssegnazioneTeam> SlotModificabile(ComandoSlot cmd)
        {
            var barca = await _dbContext.Barche.SingleOrDefaultAsync(b => b.Id == cmd.BarcaId);
            if (barca == null)
                throw new OperazioneNonConsentitaException("La barca non esiste più.");
            if (cmd.Data < barca.Arrivo || cmd.Data > barca.Partenza)
                throw new OperazioneNonConsentitaException("In quel giorno la barca non è in porto.");
            if (cmd.Data < cmd.Oggi)
                throw new OperazioneNonConsentitaException("I giorni passati non si modificano.");
            if (!Enum.IsDefined(cmd.Slot))
                throw new OperazioneNonConsentitaException("Lo slot non esiste.");

            // Il database in memoria non fa rispettare l'indice univoco: un solo team per slot lo garantisce il servizio.
            var attuale = await _dbContext.AssegnazioniTeam
                .Include(a => a.Team)
                .Include(a => a.Persone)
                .SingleOrDefaultAsync(a => a.BarcaId == cmd.BarcaId && a.Data == cmd.Data && a.Slot == cmd.Slot);

            if (attuale?.Team?.DataArchiviazione != null)
                throw new OperazioneNonConsentitaException("Lo slot appartiene a un team archiviato e non è modificabile.");

            if (attuale?.TeamId != cmd.TeamAttualeId)
                throw new OperazioneNonConsentitaException("Lo slot è cambiato nel frattempo: ricarica la pagina.");

            return attuale;
        }

        private Task<SlotNonLavorativo> Blocco(ComandoSlot cmd) =>
            _dbContext.SlotNonLavorativi
                .SingleOrDefaultAsync(s => s.BarcaId == cmd.BarcaId && s.Data == cmd.Data && s.Slot == cmd.Slot);

        // Chi in quel giorno e slot lavora su un'altra barca, con il nome del sito.
        private Task<Dictionary<Guid, string>> OccupatiAltrove(Guid barcaId, DateOnly data, Slot slot) =>
            OccupatiAltrove(_dbContext, barcaId, data, slot);

        internal static async Task<Dictionary<Guid, string>> OccupatiAltrove(
            PortPlannerDbContext dbContext, Guid barcaId, DateOnly data, Slot slot)
        {
            var righe = await dbContext.AssegnazioniPersone
                .Where(p => p.AssegnazioneTeam.Data == data
                    && p.AssegnazioneTeam.Slot == slot
                    && !p.NonSvolto
                    && p.AssegnazioneTeam.BarcaId != barcaId)
                .Select(p => new { p.DipendenteId, Sito = p.AssegnazioneTeam.Barca.Sito.Nome })
                .ToListAsync();

            return righe.GroupBy(r => r.DipendenteId).ToDictionary(g => g.Key, g => g.First().Sito);
        }

        private async Task<AssegnazioneTeam> Sostituisci(ComandoSlot cmd, AssegnazioneTeam attuale, TurnoSalvatoDTO nuovo)
        {
            if (attuale != null)
            {
                await Richiesta.ScollegaDaAssegnazioni(_dbContext, attuale.Persone);
                _dbContext.AssegnazioniPersone.RemoveRange(attuale.Persone);
                _dbContext.AssegnazioniTeam.Remove(attuale);
            }

            if (nuovo == null)
                return null;

            var turno = new AssegnazioneTeam
            {
                BarcaId = cmd.BarcaId,
                Data = cmd.Data,
                Slot = cmd.Slot,
                TeamId = nuovo.TeamId,
                Origine = nuovo.Origine,
                Persone = nuovo.Persone
                    .Select(p => new AssegnazionePersona
                    {
                        DipendenteId = p.DipendenteId, Ruolo = p.Ruolo,
                        NonSvolto = p.NonSvolto, AssegnatoIl = p.AssegnatoIl
                    })
                    .ToList()
            };
            _dbContext.AssegnazioniTeam.Add(turno);
            return turno;
        }

        private static TurnoSalvatoDTO Fotografia(AssegnazioneTeam turno) => turno == null ? null : new TurnoSalvatoDTO
        {
            TeamId = turno.TeamId,
            Origine = turno.Origine,
            Persone = turno.Persone
                .Select(p => new PersonaSalvataDTO
                {
                    DipendenteId = p.DipendenteId, Ruolo = p.Ruolo,
                    NonSvolto = p.NonSvolto, AssegnatoIl = p.AssegnatoIl
                })
                .ToList()
        };
    }
}
