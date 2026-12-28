using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Pianificazione
{
    public enum AzioneGestioneBarca { CambiaGestore, Blocca, Ripristina }

    public class GestisciBarcaCommand
    {
        public Guid BarcaId { get; set; }
        public string Versione { get; set; }
        public AzioneGestioneBarca Azione { get; set; }
        public DateOnly? Data { get; set; }
        public Slot? Slot { get; set; }
        public Guid? NuovoTeamId { get; set; }
        public DateOnly Oggi { get; set; }
        public DateTimeOffset Istante { get; set; }
        public bool Confermato { get; set; }
    }

    public class ScegliSlotBarcaCommand
    {
        public Guid BarcaId { get; set; }
        public string Versione { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Guid TeamId { get; set; }
        public Guid CapogruppoId { get; set; }
        public DateOnly Oggi { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class AnteprimaGestioneBarcaDTO
    {
        public bool Conferma { get; set; }
        public string Barca { get; set; }
        public string Team { get; set; }
        public string NuovoTeam { get; set; }
        public Slot[] SlotTolti { get; set; }
        public int Persone { get; set; }
        public int Pendenti { get; set; }
        public int Accettate { get; set; }
        public int Imposti { get; set; }
        public int GiorniBloccati { get; set; }
        public int Avvisati { get; set; }
    }

    public class EsitoGestioneBarcaDTO
    {
        public string Barca { get; set; }
        public string Team { get; set; }
        public int Avvisati { get; set; }
        public bool Aggiunto { get; set; }
        public AnnullaGestioneBarcaDTO Annulla { get; set; }
        public Dictionary<Guid, List<Guid>> NotifichePerDipendente { get; set; } = new();
    }

    public class AnnullaGestioneBarcaDTO
    {
        public Guid BarcaId { get; set; }
        public string Versione { get; set; }
        public bool RipristinaGestore { get; set; }
        public Guid? GestorePrecedente { get; set; }
        public IReadOnlyList<SlotBarcaPrecedenteDTO> Slot { get; set; }
        public IReadOnlyList<Guid> Avvisi { get; set; }
        public Guid? TeamId { get; set; }
        public Guid? CapogruppoId { get; set; }
    }

    public class SlotBarcaPrecedenteDTO
    {
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public bool? Bloccato { get; set; }
        public bool RipristinaTurno { get; set; }
        public TurnoSalvatoDTO Turno { get; set; }
        public IReadOnlyList<Guid> Richieste { get; set; }
        public IReadOnlyList<Guid> NotificaIds { get; set; }
        public IReadOnlyList<Guid> PersoneDaFuori { get; set; }
    }

    public partial class PianificazioneService
    {
        private const string BarcaCambiata = "La gestione della barca è cambiata nel frattempo: ricarica la pagina.";

        public async Task<AnteprimaGestioneBarcaDTO> Query(GestisciBarcaCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var piano = await PianoGestione(cmd, traccia: false);
            return piano.Anteprima;
        }

        public async Task<EsitoGestioneBarcaDTO> Handle(GestisciBarcaCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var piano = await PianoGestione(cmd, traccia: true);
            if (piano.Anteprima.Conferma && !cmd.Confermato)
                throw new OperazioneNonConsentitaException("Conferma gli effetti prima di proseguire.");

            var barca = piano.Stato.Barca;
            var precedenti = new List<SlotBarcaPrecedenteDTO>();
            var notifiche = new List<Notifica>();
            foreach (var turno in piano.TurniDaTogliere)
            {
                var slot = Comando(barca.Id, turno.Data, turno.Slot, cmd.Oggi, cmd.Istante);
                // Le notifiche si preparano prima di togliere il turno, quando le sue persone ci sono ancora.
                // Chi perde il turno lo sa sia con «Blocca» sia con «Cambia gestore».
                var perTurno = await PreparaNotificheTurnoRimosso(slot, turno);
                notifiche.AddRange(perTurno);
                var precedente = await TogliScelta(slot, turno);
                precedente.NotificaIds = perTurno.Select(n => n.Id).ToArray();
                precedenti.Add(precedente);
            }

            var cambiaGestore = cmd.Azione == AzioneGestioneBarca.CambiaGestore;
            var gestorePrecedente = barca.Gestione?.TeamGestoreId;
            var avvisi = new List<Guid>();
            if (cambiaGestore)
            {
                AvvisaCambioGestore(piano, cmd.Istante, avvisi);
                ImpostaGestore(barca, piano.NuovoTeam.Id);
            }
            else
            {
                var data = cmd.Data.Value;
                var blocca = cmd.Azione == AzioneGestioneBarca.Blocca;
                foreach (var fascia in piano.Fasce)
                {
                    var blocco = barca.SlotNonLavorativi.SingleOrDefault(b => b.Data == data && b.Slot == fascia);
                    var precedente = precedenti.FindIndex(p => p.Slot == fascia);
                    if (precedente >= 0)
                        precedenti[precedente].Bloccato = blocco != null;
                    else if ((blocco != null) != blocca)
                        precedenti.Add(new SlotBarcaPrecedenteDTO
                        {
                            Data = data,
                            Slot = fascia,
                            Bloccato = blocco != null,
                            RipristinaTurno = false,
                            Richieste = Array.Empty<Guid>()
                        });
                    ImpostaBlocco(barca.Id, data, fascia, blocco, blocca);
                }
                if (piano.TurniDaTogliere.Length > 0 && barca.Gestione.TeamGestore.CapogruppoId is Guid destinatario)
                    avvisi.Add(PreparaAvvisoBarca(destinatario, TipoAvvisoInformativo.SlotSegnatoNonLavorativo,
                        "Slot segnato non lavorativo dal supervisore",
                        $"Il {data:dd/MM/yyyy} il supervisore ha bloccato {piano.Fasce.Length} fasce su {barca.Nome}.",
                        LinkBarcaCapogruppo(barca.Id), cmd.Istante));
            }

            var versione = await SalvaBarca(barca.Id, precedenti, cambiaGestore);
            var notifichePerDipendente = NotificheService.RegistraNotifiche(notifiche, out _);
            return new EsitoGestioneBarcaDTO
            {
                Barca = barca.Nome,
                Team = piano.NuovoTeam?.Nome ?? piano.Anteprima.Team,
                Avvisati = avvisi.Count,
                Aggiunto = false,
                Annulla = new AnnullaGestioneBarcaDTO
                {
                    BarcaId = barca.Id,
                    Versione = versione,
                    RipristinaGestore = cambiaGestore,
                    GestorePrecedente = gestorePrecedente,
                    Slot = precedenti,
                    Avvisi = avvisi
                },
                NotifichePerDipendente = notifichePerDipendente
            };
        }

        public async Task<EsitoGestioneBarcaDTO> Handle(ScegliSlotBarcaCommand cmd)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var stato = await CaricaStatoBarca(cmd.BarcaId, traccia: true);
            if (stato == null || !PuoPianificare(stato.Barca, cmd.TeamId, cmd.CapogruppoId))
                throw new OperazioneNonConsentitaException("La barca non è gestita dal tuo team.");
            VerificaVersione(stato, cmd.Versione);
            var barca = stato.Barca;
            VerificaGiorno(barca, cmd.Data, cmd.Oggi);
            VerificaFascia(cmd.Slot);
            if (RichiesteTempo.InizioSlot(cmd.Data, cmd.Slot) <= cmd.Istante)
                throw new OperazioneNonConsentitaException("Lo slot è già iniziato.");
            if (barca.SlotNonLavorativi.Any(b => b.Data == cmd.Data && b.Slot == cmd.Slot))
                throw new OperazioneNonConsentitaException("Lo slot è non lavorativo.");

            var slot = Comando(barca.Id, cmd.Data, cmd.Slot, cmd.Oggi, cmd.Istante);
            var turno = barca.AssegnazioniTeam.SingleOrDefault(t => t.Data == cmd.Data && t.Slot == cmd.Slot);
            if (turno != null && (turno.TeamId != cmd.TeamId || turno.Origine != OrigineAssegnazione.Capogruppo))
                throw new OperazioneNonConsentitaException("Lo slot è occupato da un'assegnazione protetta.");

            var notifiche = new List<Notifica>();
            SlotBarcaPrecedenteDTO precedente;
            if (turno == null)
            {
                var team = await _dbContext.Team.Include(t => t.Membri).ThenInclude(m => m.Utente).SingleAsync(t => t.Id == cmd.TeamId);
                var (persone, _) = await MembriPerSlot(slot, team);
                foreach (var persona in persone)
                {
                    persona.AssegnatoIl = cmd.Istante;
                    notifiche.Add(NotificheService.PreparaNuovoTurno(persona.DipendenteId, barca.Id, cmd.Data,
                        cmd.Slot, barca.Nome, barca.Sito.Nome, cmd.Istante));
                }
                _dbContext.Notifiche.AddRange(notifiche);
                await Sostituisci(slot, null, new TurnoSalvatoDTO
                {
                    TeamId = team.Id, Origine = OrigineAssegnazione.Capogruppo, Persone = persone
                });
                precedente = new SlotBarcaPrecedenteDTO
                {
                    Data = cmd.Data,
                    Slot = cmd.Slot,
                    RipristinaTurno = true,
                    Richieste = Array.Empty<Guid>()
                };
            }
            else
            {
                notifiche = await PreparaNotificheTurnoRimosso(slot, turno);
                precedente = await TogliScelta(slot, turno);
            }

            var perDipendente = NotificheService.RegistraNotifiche(notifiche, out var ids);
            precedente.NotificaIds = ids;
            var precedenti = new[] { precedente };
            var versione = await SalvaBarca(barca.Id, precedenti, false);
            return new EsitoGestioneBarcaDTO
            {
                Barca = barca.Nome,
                Team = barca.Gestione.TeamGestore.Nome,
                Avvisati = 0,
                Aggiunto = turno == null,
                Annulla = new AnnullaGestioneBarcaDTO
                {
                    BarcaId = barca.Id,
                    Versione = versione,
                    RipristinaGestore = false,
                    Slot = precedenti,
                    Avvisi = Array.Empty<Guid>(),
                    TeamId = cmd.TeamId,
                    CapogruppoId = cmd.CapogruppoId
                },
                NotifichePerDipendente = perDipendente
            };
        }

        public async Task<Dictionary<Guid, List<Guid>>> Handle(AnnullaGestioneBarcaDTO cmd, DateOnly oggi, DateTimeOffset istante)
        {
            using var operazione = await TeamMutationGate.Shared.EntraAsync();
            var stato = await CaricaStatoBarca(cmd.BarcaId, traccia: true);
            if (cmd.TeamId.HasValue && (stato == null || !PuoPianificare(stato.Barca, cmd.TeamId, cmd.CapogruppoId)))
                throw new OperazioneNonConsentitaException("La barca non è più gestita dal tuo team.");
            VerificaVersione(stato, cmd.Versione);
            var barca = stato.Barca;
            if (cmd.GestorePrecedente is Guid gestore && !await _dbContext.Team.AnyAsync(t => t.Id == gestore && t.DataArchiviazione == null))
                throw new OperazioneNonConsentitaException("Il team gestore precedente è stato archiviato.");

            var notificheModificate = new List<Notifica>();
            foreach (var precedente in cmd.Slot)
            {
                // Il cambio di gestione può aver tolto scelte anche nello storico della permanenza.
                if (!cmd.RipristinaGestore)
                    VerificaGiorno(barca, precedente.Data, oggi);
                if (cmd.TeamId.HasValue && RichiesteTempo.InizioSlot(precedente.Data, precedente.Slot) <= istante)
                    throw new OperazioneNonConsentitaException("Lo slot è già iniziato.");
                if (precedente.Turno != null)
                    await VerificaRipristinoTurno(barca.Id, precedente);
            }

            foreach (var precedente in cmd.Slot)
            {
                var slot = Comando(barca.Id, precedente.Data, precedente.Slot, oggi, istante);
                if (precedente.Bloccato is bool prima)
                    ImpostaBlocco(barca.Id, slot.Data, slot.Slot,
                        barca.SlotNonLavorativi.SingleOrDefault(b => b.Data == slot.Data && b.Slot == slot.Slot), prima);

                var attuale = barca.AssegnazioniTeam.SingleOrDefault(t => t.Data == slot.Data && t.Slot == slot.Slot);
                // Per una nuova scelta il turno precedente è vuoto. La versione protegge il turno attuale.
                var destinatari = precedente.Turno?.Persone.Select(p => p.DipendenteId).ToList()
                    ?? attuale?.Persone.Select(p => p.DipendenteId).ToList() ?? new List<Guid>();
                notificheModificate.AddRange(await NotificheService.PreparaAnnullamentoTurni(
                    _dbContext, precedente.NotificaIds?.ToList(), destinatari,
                    precedente.Data, precedente.Slot, barca.Nome, barca.Sito.Nome, istante));
                if (!precedente.RipristinaTurno)
                    continue;
                if (!StessoTurno(attuale, precedente.Turno))
                {
                    if (attuale != null)
                        await AnnullaRichieste(slot, attuale.TeamId, salva: false);
                    var turno = await Sostituisci(slot, attuale, precedente.Turno);
                    if (turno != null && precedente.Richieste.Count > 0)
                        await Richiesta.RipristinaPerSlot(_dbContext, new RipristinaRichiesteSlotCommand
                        {
                            RichiestaIds = precedente.Richieste.ToList(), Istante = istante
                        }, turno);
                }
            }

            if (cmd.RipristinaGestore)
                ImpostaGestore(barca, cmd.GestorePrecedente);
            if (cmd.Avvisi.Count > 0)
                _dbContext.Avvisi.RemoveRange(await _dbContext.Avvisi.Where(a => cmd.Avvisi.Contains(a.Id)).ToListAsync());
            await SalvaBarca(barca.Id, cmd.Slot, cmd.RipristinaGestore);
            var notifichePerDipendente = NotificheService.RegistraNotifiche(notificheModificate, out _);
            return notifichePerDipendente;
        }

        private sealed class PianoBarca
        {
            public StatoBarca Stato { get; set; }
            public Team NuovoTeam { get; set; }
            public Slot[] Fasce { get; set; }
            public AssegnazioneTeam[] TurniDaTogliere { get; set; }
            public AnteprimaGestioneBarcaDTO Anteprima { get; set; }
        }

        private async Task<PianoBarca> PianoGestione(GestisciBarcaCommand cmd, bool traccia)
        {
            var stato = await CaricaStatoBarca(cmd.BarcaId, traccia);
            VerificaVersione(stato, cmd.Versione);
            var barca = stato.Barca;
            var gestore = barca.Gestione?.TeamGestore;
            var turni = barca.AssegnazioniTeam.AsEnumerable();
            Team nuovo = null;
            Slot[] fasce = Array.Empty<Slot>();
            var cambia = cmd.Azione == AzioneGestioneBarca.CambiaGestore;
            if (cambia)
            {
                if (cmd.NuovoTeamId == null || cmd.NuovoTeamId == gestore?.Id)
                    throw new OperazioneNonConsentitaException("Seleziona un altro team.");
                var squadra = traccia ? _dbContext.Team.AsTracking() : _dbContext.Team.AsNoTracking();
                nuovo = await squadra.SingleOrDefaultAsync(t => t.Id == cmd.NuovoTeamId && t.DataArchiviazione == null)
                    ?? throw new OperazioneNonConsentitaException("Il team non esiste più o è archiviato.");
            }
            else
            {
                if (gestore == null || gestore.DataArchiviazione.HasValue || cmd.Data == null || !Enum.IsDefined(cmd.Azione))
                    throw new OperazioneNonConsentitaException("Per modificare gli slot occorrono un gestore attivo e una data valida.");
                VerificaGiorno(barca, cmd.Data.Value, cmd.Oggi);
                if (cmd.Slot is Slot fascia)
                    VerificaFascia(fascia);

                fasce = cmd.Slot.HasValue ? new[] { cmd.Slot.Value } : FasceBarca;
                var bloccate = barca.SlotNonLavorativi.Count(b => b.Data == cmd.Data && fasce.Contains(b.Slot));
                if (cmd.Azione == AzioneGestioneBarca.Blocca && bloccate == fasce.Length ||
                    cmd.Azione == AzioneGestioneBarca.Ripristina && bloccate != fasce.Length)
                    throw new OperazioneNonConsentitaException("Lo stato dei blocchi non permette l'operazione: ricarica la pagina.");
                turni = turni.Where(t => t.Data == cmd.Data && fasce.Contains(t.Slot));
            }

            var daTogliere = turni.Where(t => t.Origine == OrigineAssegnazione.Capogruppo &&
                (cambia ? t.TeamId == gestore?.Id : cmd.Azione == AzioneGestioneBarca.Blocca))
                .OrderBy(t => t.Data).ThenBy(t => t.Slot).ToArray();
            var persone = daTogliere.SelectMany(t => t.Persone).ToList();
            var personaIds = persone.Select(p => p.Id).ToHashSet();
            var posizioni = daTogliere.Select(t => (t.Data, t.Slot, Team: (Guid?)t.TeamId)).ToHashSet();
            var richieste = stato.Richieste.Where(r => posizioni.Contains((r.Data, r.Slot, r.TeamRichiedenteId)) ||
                (r.AssegnazionePersonaId is Guid id && personaIds.Contains(id))).ToList();

            var capigruppo = cambia
                ? new[] { gestore?.CapogruppoId, nuovo.CapogruppoId }.OfType<Guid>().Distinct().Count()
                : daTogliere.Length > 0 && gestore.CapogruppoId.HasValue ? 1 : 0;
            return new PianoBarca
            {
                Stato = stato,
                NuovoTeam = nuovo,
                Fasce = fasce,
                TurniDaTogliere = daTogliere,
                Anteprima = new AnteprimaGestioneBarcaDTO
                {
                    Conferma = cambia ? gestore != null : daTogliere.Length > 0,
                    Barca = barca.Nome,
                    Team = gestore?.Nome,
                    NuovoTeam = nuovo?.Nome,
                    SlotTolti = daTogliere.Select(t => t.Slot).ToArray(),
                    Persone = persone.Select(p => p.DipendenteId).Distinct().Count(),
                    Pendenti = richieste.Count(r => r.Stato == StatoRichiesta.InAttesa),
                    Accettate = richieste.Count(r =>
                        r.Stato == StatoRichiesta.Accettata && r.AssegnazionePersonaId.HasValue),
                    Imposti = turni.Count(t => t.Origine == OrigineAssegnazione.Supervisore),
                    GiorniBloccati = barca.SlotNonLavorativi.GroupBy(b => b.Data)
                        .Count(g => g.Count() == FasceBarca.Length),
                    Avvisati = capigruppo
                }
            };
        }

        private async Task<SlotBarcaPrecedenteDTO> TogliScelta(ComandoSlot slot, AssegnazioneTeam turno)
        {
            var fotografia = Fotografia(turno);
            // Chi non è del team del turno (richiesta accettata o aggiunta del supervisore): all'annullamento
            // non si pretende che lo sia, altrimenti il turno non tornerebbe mai.
            var ids = fotografia.Persone.Select(p => p.DipendenteId).ToArray();
            var daFuori = await _dbContext.Dipendenti
                .Where(d => ids.Contains(d.Id) && d.TeamId != turno.TeamId)
                .Select(d => d.Id)
                .ToArrayAsync();
            var richieste = await AnnullaRichieste(slot, turno.TeamId, salva: false);
            await Sostituisci(slot, turno, null);
            return new SlotBarcaPrecedenteDTO
            {
                Data = slot.Data,
                Slot = slot.Slot,
                RipristinaTurno = true,
                Turno = fotografia,
                Richieste = richieste,
                PersoneDaFuori = daFuori
            };
        }

        private async Task VerificaRipristinoTurno(Guid barcaId, SlotBarcaPrecedenteDTO prima)
        {
            var foto = prima.Turno;
            var ids = foto.Persone.Select(p => p.DipendenteId).Distinct().ToArray();
            if (!await _dbContext.Team.AnyAsync(t => t.Id == foto.TeamId && t.DataArchiviazione == null))
                throw new OperazioneNonConsentitaException("Il team del turno è stato archiviato: impossibile annullare.");

            var persone = await _dbContext.Dipendenti
                .Where(d => ids.Contains(d.Id))
                .Select(d => new { d.Id, d.TeamId, Nome = d.Utente.NomeCompleto })
                .ToListAsync();
            if (persone.Count != ids.Length)
                throw new OperazioneNonConsentitaException("Una persona del turno non esiste più: impossibile annullare.");

            var occupati = await OccupatiAltrove(barcaId, prima.Data, prima.Slot);
            var occupata = persone.FirstOrDefault(p => occupati.ContainsKey(p.Id));
            if (occupata != null)
                throw new OperazioneNonConsentitaException(
                    $"{occupata.Nome} in questo slot lavora su {occupati[occupata.Id]}: impossibile annullare.");

            // Chi era del team quando il turno è stato tolto deve esserlo ancora. Chi era entrato da fuori
            // (richiesta accettata o aggiunta del supervisore) non è mai stato del team: non si controlla.
            if (foto.Origine != OrigineAssegnazione.Capogruppo)
                return;
            var daFuori = prima.PersoneDaFuori ?? Array.Empty<Guid>();
            var spostata = persone.FirstOrDefault(p => p.TeamId != foto.TeamId && !daFuori.Contains(p.Id));
            if (spostata != null)
                throw new OperazioneNonConsentitaException($"{spostata.Nome} non è più nel team: impossibile annullare.");
        }

        private async Task<string> SalvaBarca(Guid id, IEnumerable<SlotBarcaPrecedenteDTO> slot, bool cambiaGestore)
        {
            var chiavi = slot.Select(s => new ChiaveSlot(id, s.Data, s.Slot));
            await TeamMutationGate.Shared.SalvaSlot(_dbContext, chiavi, () => _dbContext.SaveChangesAsync());
            if (cambiaGestore)
                TeamMutationGate.Shared.RegistraGestioneBarca(id);
            return VersioneBarca(await CaricaStatoBarca(id));
        }

        private void ImpostaGestore(Barca barca, Guid? teamId)
        {
            if (barca.Gestione == null)
                _dbContext.GestioniBarche.Add(new GestioneBarca { BarcaId = barca.Id, TeamGestoreId = teamId });
            else
                barca.Gestione.TeamGestoreId = teamId;
        }

        private void ImpostaBlocco(Guid id, DateOnly data, Slot slot, SlotNonLavorativo attuale, bool blocca)
        {
            if (blocca && attuale == null)
                _dbContext.SlotNonLavorativi.Add(new SlotNonLavorativo { BarcaId = id, Data = data, Slot = slot });
            else if (!blocca && attuale != null)
                _dbContext.SlotNonLavorativi.Remove(attuale);
        }

        private void VerificaVersione(StatoBarca stato, string versione)
        {
            if (stato == null)
                throw new OperazioneNonConsentitaException("La barca non esiste più.");
            if (VersioneBarca(stato) != versione)
                throw new OperazioneNonConsentitaException(BarcaCambiata);
        }

        private static void VerificaGiorno(Barca barca, DateOnly data, DateOnly oggi)
        {
            if (data < barca.Arrivo || data > barca.Partenza || data < oggi)
                throw new OperazioneNonConsentitaException("I giorni passati o fuori dalla permanenza non si modificano.");
        }

        private static void VerificaFascia(Slot slot)
        {
            if (!Enum.IsDefined(slot))
                throw new OperazioneNonConsentitaException("Lo slot non esiste.");
        }

        private static ComandoSlot Comando(Guid id, DateOnly data, Slot slot, DateOnly oggi, DateTimeOffset istante) =>
            new RimuoviTeamCommand { BarcaId = id, Data = data, Slot = slot, Oggi = oggi, Istante = istante };

        private void AvvisaCambioGestore(PianoBarca piano, DateTimeOffset istante, List<Guid> ids)
        {
            var barca = piano.Stato.Barca;
            var dettaglio = $"{barca.Sito.Nome} · dal {barca.Arrivo:dd/MM/yyyy} al {barca.Partenza:dd/MM/yyyy}.";
            var precedente = barca.Gestione?.TeamGestore?.CapogruppoId;
            var nuovo = piano.NuovoTeam.CapogruppoId;
            if (precedente is Guid uscente && uscente != nuovo)
                ids.Add(PreparaAvvisoBarca(uscente, TipoAvvisoInformativo.TeamGestoreRimosso,
                    $"Il tuo team non gestisce più {barca.Nome}", dettaglio, "/Capogruppo/Home", istante));
            if (nuovo is Guid entrante)
                ids.Add(PreparaAvvisoBarca(entrante, TipoAvvisoInformativo.TeamGestoreAssegnato,
                    $"Il tuo team gestisce ora {barca.Nome}", dettaglio, LinkBarcaCapogruppo(barca.Id), istante));
        }

        private Guid PreparaAvvisoBarca(Guid destinatario, TipoAvvisoInformativo tipo, string titolo,
            string dettaglio, string link, DateTimeOffset istante)
        {
            var avviso = AvvisiService.Prepara(new CreaAvvisoCommand
            {
                CapogruppoId = destinatario, Tipo = tipo, Titolo = titolo.Length <= 120 ? titolo : titolo[..119] + "…",
                Dettaglio = dettaglio.Length <= 500 ? dettaglio : dettaglio[..499] + "…", Link = link, Data = istante
            });
            _dbContext.Avvisi.Add(avviso);
            return avviso.Id;
        }

        private static string LinkBarcaCapogruppo(Guid id) => $"/Capogruppo/GestioneBarca?barcaId={id}";
    }
}
