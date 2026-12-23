using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Tests
{
    // I comandi della 2.1: aggiungi, sostituisci, rimuovi e annulla.
    public class ComandiPersonaTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;

        private readonly DbContextOptions<PortPlannerDbContext> _opzioni =
            ContestoDiTest.Opzioni();

        private readonly TeamMutationGate _gate = new();

        public ComandiPersonaTests()
        {
            using var contesto = ContestoDiTest.ConSeed(_opzioni, Oggi);
        }

        // Ogni comando ha il suo contesto, come una richiesta web.
        private async Task<EsitoPersonaDTO> Esegui(Func<PianificazioneService, Task<EsitoPersonaDTO>> comando)
        {
            using var contesto = ContestoDiTest.Apri(_opzioni);
            return await comando(new PianificazioneService(contesto, ServiziDiTest.Validazione(contesto), new RichiesteService(contesto, _gate),
                ServiziDiTest.Assenze(contesto), ServiziDiTest.Avvisi(contesto), _gate));
        }

        private T Leggi<T>(Func<PortPlannerDbContext, T> query)
        {
            using var contesto = ContestoDiTest.Apri(_opzioni);
            return query(contesto);
        }

        private Guid Persona(string cognome) => Leggi(c => c.Dipendenti.Single(d => d.Utente.Cognome == cognome).Id);

        private T Comando<T>(T cmd, int daOggi = 0, Slot slot = Slot.Dalle6Alle12) where T : ComandoPersona
        {
            cmd.BarcaId = Leggi(c => c.Barche.Single(b => b.Nome == "Barca A").Id);
            cmd.Data = Oggi.AddDays(daOggi);
            cmd.Slot = slot;
            cmd.TeamAttualeId = Leggi(c => c.AssegnazioniTeam
                .Where(a => a.BarcaId == cmd.BarcaId && a.Data == cmd.Data && a.Slot == slot)
                .Select(a => (Guid?)a.TeamId)
                .SingleOrDefault());
            cmd.Oggi = Oggi;
            cmd.Istante = RichiesteTempo.InizioSlot(Oggi, slot).AddHours(-24);
            return cmd;
        }

        private List<(Guid Id, Ruolo Ruolo)> NelloSlot(ComandoSlot cmd) => Leggi(c => c.AssegnazioniPersone
            .Where(p => p.AssegnazioneTeam.BarcaId == cmd.BarcaId && p.AssegnazioneTeam.Data == cmd.Data && p.AssegnazioneTeam.Slot == cmd.Slot)
            .AsEnumerable()
            .Select(p => (p.DipendenteId, p.Ruolo))
            .ToList());

        private AssegnazioneTeam Turno(ComandoSlot cmd) => Leggi(c => c.AssegnazioniTeam
            .Single(a => a.BarcaId == cmd.BarcaId && a.Data == cmd.Data && a.Slot == cmd.Slot));

        private Richiesta RichiestaDiLongo() => Leggi(c => c.Richieste
            .Single(r => r.Stato == StatoRichiesta.Accettata && r.Dipendente.Utente.Cognome == "Longo"));

        private List<Notifica> Notifiche(Guid dipendenteId, TipoNotifica tipo, DateTimeOffset data) =>
            Leggi(c => c.Notifiche
                .Where(n => n.DipendenteId == dipendenteId && n.Tipo == tipo && n.Data == data)
                .ToList());

        // Il turno dove il seed ha Davide Longo, entrato con una richiesta accettata.
        private T ComandoDiLongo<T>(T cmd) where T : ComandoPersona => Comando(cmd, daOggi: 3);

        [Fact]
        public async Task Aggiungendo_la_persona_entra_e_il_turno_resta_della_sua_origine()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio });
            var origine = Turno(cmd).Origine;

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Contains((cmd.DipendenteId, Ruolo.Operaio), NelloSlot(cmd));
            Assert.Equal(cmd.DipendenteId, esito.Entrato);
            Assert.Equal(OrigineAssegnazione.Capogruppo, origine);
            Assert.Equal(origine, Turno(cmd).Origine);
        }

        [Fact]
        public async Task I_comandi_2_1_attendono_il_gate_condiviso_e_leggono_lo_stato_dopo_il_rilascio()
        {
            var aggiunta = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio });
            var prima = NelloSlot(aggiunta).ToHashSet();
            Task<EsitoPersonaDTO> operazione;
            using (await _gate.EntraAsync())
            {
                operazione = Esegui(s => s.Handle(aggiunta));
                Assert.False(operazione.IsCompleted);
                Assert.True(prima.SetEquals(NelloSlot(aggiunta)));
            }

            var esito = await operazione;
            Assert.Contains((aggiunta.DipendenteId, Ruolo.Operaio), NelloSlot(aggiunta));
            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand { Entrato = esito.Entrato })));
            Assert.True(prima.SetEquals(NelloSlot(aggiunta)));
        }

        [Fact]
        public async Task Chi_e_gia_nello_slot_non_si_aggiunge_con_un_altro_ruolo()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Conti"), Ruolo = Ruolo.Operaio });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));
        }

        [Fact]
        public async Task Chi_lavora_su_un_altro_sito_nello_stesso_slot_non_si_aggiunge()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio });
            using (var contesto = ContestoDiTest.Apri(_opzioni))
            {
                contesto.AssegnazioniTeam.Add(new AssegnazioneTeam
                {
                    BarcaId = contesto.Barche.Single(b => b.Nome == "Barca B").Id,
                    Data = cmd.Data,
                    Slot = cmd.Slot,
                    TeamId = contesto.Team.Single(t => t.Nome == "Team 5").Id,
                    Persone = { new AssegnazionePersona { DipendenteId = cmd.DipendenteId, Ruolo = Ruolo.Operaio } }
                });
                contesto.SaveChanges();
            }

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));

            Assert.Contains("Sito 2", errore.Message);
        }

        [Fact]
        public async Task Un_ruolo_fuori_competenza_si_inserisce_con_anomalia()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Gruista });

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Contains((cmd.DipendenteId, Ruolo.Gruista), NelloSlot(cmd));
            Assert.Equal("Assegnato come gruista senza competenza né patente gru", esito.AnomaliaDiRuolo);
        }

        [Fact]
        public async Task In_un_giorno_passato_o_senza_team_non_si_cambia_nulla()
        {
            var vuoto = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio },
                slot: Slot.Dalle12Alle18);
            var passato = Comando(new RimuoviPersonaCommand { DipendenteId = Persona("Fontana") });
            passato.Oggi = Oggi.AddDays(1);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(vuoto)));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(passato)));
        }

        [Fact]
        public async Task Rimuovendo_e_annullando_torna_con_lo_stesso_ruolo()
        {
            var cmd = Comando(new RimuoviPersonaCommand { DipendenteId = Persona("Neri") });
            var originale = DataAssegnazione(cmd, cmd.DipendenteId);
            Assert.NotNull(originale);
            var prima = NelloSlot(cmd);

            var esito = await Esegui(s => s.Handle(cmd));
            Assert.DoesNotContain(NelloSlot(cmd), p => p.Id == cmd.DipendenteId);
            Assert.Equal("Giorgio Neri", esito.NomeUscito);

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand { Uscito = esito.Uscito, RichiestaIds = esito.RichiestaIds })));

            Assert.Equal(originale, DataAssegnazione(cmd, cmd.DipendenteId));
            Assert.Equal(prima.OrderBy(p => p.Id), NelloSlot(cmd).OrderBy(p => p.Id));
        }

        [Fact]
        public async Task Rimuovendo_persona_crea_notifica_TurnoRimosso()
        {
            var cmd = Comando(new RimuoviPersonaCommand { DipendenteId = Persona("Fontana") });

            await Esegui(s => s.Handle(cmd));

            var notifica = Assert.Single(Notifiche(cmd.DipendenteId, TipoNotifica.TurnoRimosso, cmd.Istante));
            Assert.Equal("Turno tolto", notifica.Titolo);
            Assert.Contains("Mar 17 nov · 6 – 12 · Barca A · Sito 1", notifica.Dettaglio);
            Assert.Contains("è stato annullato", notifica.Dettaglio);
        }

        [Fact]
        public async Task Sostituendo_chi_entra_prende_il_ruolo_e_annullando_torna_tutto()
        {
            var cmd = Comando(new SostituisciPersonaCommand { EsceId = Persona("Fontana"), EntraId = Persona("Pini") });
            var originale = DataAssegnazione(cmd, cmd.EsceId);
            Assert.NotNull(originale);
            var prima = NelloSlot(cmd);

            var esito = await Esegui(s => s.Handle(cmd));
            Assert.Equal(cmd.Istante, DataAssegnazione(cmd, cmd.EntraId));
            Assert.Contains((cmd.EntraId, Ruolo.Operaio), NelloSlot(cmd));
            Assert.DoesNotContain(NelloSlot(cmd), p => p.Id == cmd.EsceId);

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Entrato = esito.Entrato, Uscito = esito.Uscito, RichiestaIds = esito.RichiestaIds
            })));

            Assert.Equal(originale, DataAssegnazione(cmd, cmd.EsceId));
            Assert.Equal(prima.OrderBy(p => p.Id), NelloSlot(cmd).OrderBy(p => p.Id));
        }

        [Fact]
        public async Task Sostituendo_notifica_uscente_e_entrante()
        {
            var cmd = Comando(new SostituisciPersonaCommand { EsceId = Persona("Fontana"), EntraId = Persona("Pini") });

            await Esegui(s => s.Handle(cmd));

            var uscente = Assert.Single(Notifiche(cmd.EsceId, TipoNotifica.TurnoRimosso, cmd.Istante));
            var entrante = Assert.Single(Notifiche(cmd.EntraId, TipoNotifica.AggiuntaAdAltroTeamPerSlot, cmd.Istante));
            Assert.Equal("Turno tolto", uscente.Titolo);
            Assert.Equal("Aggiunta al Team 2 per uno slot", entrante.Titolo);
            Assert.DoesNotContain("Preavviso breve", entrante.Dettaglio);
        }

        [Fact]
        public async Task Annullando_non_letta_la_elimina()
        {
            var cmd = Comando(new RimuoviPersonaCommand { DipendenteId = Persona("Fontana") });
            var esito = await Esegui(s => s.Handle(cmd));
            Assert.Single(Notifiche(cmd.DipendenteId, TipoNotifica.TurnoRimosso, cmd.Istante));

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Uscito = esito.Uscito,
                RichiestaIds = esito.RichiestaIds,
                NotificaIds = esito.NotificaIds
            })));

            Assert.Empty(Notifiche(cmd.DipendenteId, TipoNotifica.TurnoRimosso, cmd.Istante));
        }

        [Fact]
        public async Task Annullando_letta_crea_correzione()
        {
            var cmd = Comando(new RimuoviPersonaCommand { DipendenteId = Persona("Fontana") });
            var esito = await Esegui(s => s.Handle(cmd));
            Leggi(c =>
            {
                c.Notifiche.Single(n => n.DipendenteId == cmd.DipendenteId
                    && n.Tipo == TipoNotifica.TurnoRimosso && n.Data == cmd.Istante).Letto = true;
                c.SaveChanges();
                return true;
            });

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Uscito = esito.Uscito,
                RichiestaIds = esito.RichiestaIds,
                NotificaIds = esito.NotificaIds
            })));

            var correzione = Assert.Single(Notifiche(cmd.DipendenteId, TipoNotifica.NuovoTurno, cmd.Istante));
            Assert.Equal("Mar 17 nov · 6 – 12 · Barca A · Sito 1 · ripristinato dopo annullamento", correzione.Dettaglio);
            Assert.True(Assert.Single(Notifiche(cmd.DipendenteId, TipoNotifica.TurnoRimosso, cmd.Istante)).Letto);
        }

        [Fact]
        public async Task Aggiungendo_una_persona_crea_la_notifica_NuovoTurno_con_lo_slot()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Moro"), Ruolo = Ruolo.Operaio });

            cmd.Istante = RichiesteTempo.InizioSlot(cmd.Data, cmd.Slot).AddMinutes(-1);
            var esito = await Esegui(s => s.Handle(cmd));

            var notifica = Assert.Single(Notifiche(cmd.DipendenteId, TipoNotifica.NuovoTurno, cmd.Istante));
            Assert.Equal("Nuovo turno assegnato", notifica.Titolo);
            Assert.Equal(cmd.Istante, DataAssegnazione(cmd, cmd.DipendenteId));
            Assert.EndsWith("è stato assegnato · Preavviso breve", notifica.Dettaglio);
            Assert.StartsWith("Mar 17 nov · 6 – 12 · Barca A · Sito 1", notifica.Dettaglio);
            Assert.Equal(new[] { notifica.Id }, esito.NotificaIds);
            Assert.Equal(new[] { notifica.Id }, esito.NotifichePerDipendente[cmd.DipendenteId]);
        }

        private DateTimeOffset? DataAssegnazione(ComandoSlot cmd, Guid id) => Leggi(c => c.AssegnazioniPersone
            .Single(p => p.DipendenteId == id && p.AssegnazioneTeam.BarcaId == cmd.BarcaId
                && p.AssegnazioneTeam.Data == cmd.Data && p.AssegnazioneTeam.Slot == cmd.Slot).AssegnatoIl);

        [Theory]
        [InlineData("Villa", true)]
        [InlineData("Villa", false)]
        [InlineData("Pini", true)]
        [InlineData("Pini", false)]
        public async Task Annullando_un_aggiunta_esterna_solo_se_letta_arriva_Turno_tolto(string cognome, bool letta)
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona(cognome), Ruolo = Ruolo.Operaio });
            cmd.Istante = RichiesteTempo.InizioSlot(cmd.Data, cmd.Slot).AddMinutes(1);
            var esito = await Esegui(s => s.Handle(cmd));
            var id = Assert.Single(esito.NotificaIds);
            Assert.Equal(id, Assert.Single(esito.NotifichePerDipendente[cmd.DipendenteId]));
            const TipoNotifica tipo = TipoNotifica.AggiuntaAdAltroTeamPerSlot;
            var notifica = Assert.Single(Notifiche(cmd.DipendenteId, tipo, cmd.Istante));
            Assert.Equal("Aggiunta al Team 2 per uno slot", notifica.Titolo);
            Assert.StartsWith("Mar 17 nov · 6 – 12 · Barca A · Sito 1", notifica.Dettaglio);
            Assert.EndsWith("è stato assegnato · Preavviso breve", notifica.Dettaglio);
            Assert.True(notifica.Dettaglio.Length <= 500);
            if (letta)
            {
                using var db = ContestoDiTest.Apri(_opzioni);
                db.Notifiche.Single(n => n.Id == id).Letto = true;
                await db.SaveChangesAsync();
            }

            var annulla = Comando(new AnnullaPersonaCommand { Entrato = esito.Entrato, NotificaIds = esito.NotificaIds });
            annulla.Istante = cmd.Istante;
            await Esegui(s => s.Handle(annulla));
            Assert.DoesNotContain(NelloSlot(cmd), p => p.Id == cmd.DipendenteId);
            if (letta)
            {
                using var db = ContestoDiTest.Apri(_opzioni);
                var ripetute = await NotificheService.PreparaAnnullamentoTurni(db, esito.NotificaIds,
                    new List<Guid> { cmd.DipendenteId }, cmd.Data, cmd.Slot, "Barca A", "Sito 1", cmd.Istante);
                Assert.Empty(ripetute);
                Assert.True(Assert.Single(Notifiche(cmd.DipendenteId, tipo, cmd.Istante)).Letto);
                Assert.Equal("Turno tolto", Assert.Single(Notifiche(cmd.DipendenteId, TipoNotifica.TurnoRimosso, cmd.Istante)).Titolo);
            }
            else
            {
                Assert.Empty(Notifiche(cmd.DipendenteId, tipo, cmd.Istante));
                Assert.Empty(Notifiche(cmd.DipendenteId, TipoNotifica.TurnoRimosso, cmd.Istante));
            }
        }

        [Fact]
        public async Task Annullando_un_inserimento_letto_la_correzione_e_Turno_tolto()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Moro"), Ruolo = Ruolo.Operaio });
            var esito = await Esegui(s => s.Handle(cmd));
            Leggi(c =>
            {
                c.Notifiche.Single(n => n.Id == esito.NotificaIds[0]).Letto = true;
                c.SaveChanges();
                return true;
            });

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Entrato = esito.Entrato, NotificaIds = esito.NotificaIds
            })));

            var correzione = Assert.Single(Notifiche(cmd.DipendenteId, TipoNotifica.TurnoRimosso, cmd.Istante));
            Assert.Contains("Mar 17 nov · 6 – 12 · Barca A · Sito 1", correzione.Dettaglio);
        }

        // Gli id arrivano dal browser del supervisore: una notifica di un altro slot non si tocca.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Annullando_non_si_toccano_le_notifiche_di_un_altro_slot(bool letta)
        {
            var fontana = Persona("Fontana");
            var estranea = new Notifica
            {
                Id = Guid.NewGuid(), DipendenteId = fontana, Tipo = TipoNotifica.NuovoTurno,
                Titolo = "Nuovo turno assegnato", Dettaglio = "Mer 18 nov · 12 – 18 · Barca B · Sito 2 · è stato assegnato",
                Link = "/Dipendente/Turni", Letto = letta, Data = DateTimeOffset.UtcNow.AddDays(-5)
            };
            Leggi(c => { c.Notifiche.Add(estranea); c.SaveChanges(); return true; });
            var prima = Leggi(c => c.Notifiche.Count());

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Entrato = fontana, NotificaIds = new List<Guid> { estranea.Id }
            })));

            Assert.Equal(letta, Leggi(c => c.Notifiche.Single(n => n.Id == estranea.Id).Letto));
            Assert.Equal(prima, Leggi(c => c.Notifiche.Count()));
        }

        [Fact]
        public async Task Una_sostituzione_rifiutata_lascia_lo_slot_e_le_richieste_come_prima()
        {
            var cmd = ComandoDiLongo(new SostituisciPersonaCommand { EsceId = Persona("Longo"), EntraId = Persona("Longo") });
            var collegata = RichiestaDiLongo().AssegnazionePersonaId;

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));

            Assert.Contains(NelloSlot(cmd), p => p.Id == cmd.EsceId);
            Assert.Equal(collegata, RichiestaDiLongo().AssegnazionePersonaId);
        }

        [Fact]
        public async Task Rimuovendo_la_richiesta_accettata_si_scollega_e_annullando_si_ricollega()
        {
            var cmd = ComandoDiLongo(new RimuoviPersonaCommand { DipendenteId = Persona("Longo") });

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Equal(new[] { RichiestaDiLongo().Id }, esito.RichiestaIds);
            Assert.Null(RichiestaDiLongo().AssegnazionePersonaId);

            await Esegui(s => s.Handle(ComandoDiLongo(new AnnullaPersonaCommand { Uscito = esito.Uscito, RichiestaIds = esito.RichiestaIds })));

            var richiesta = RichiestaDiLongo();
            var assegnazione = Leggi(c => c.AssegnazioniPersone.Include(p => p.AssegnazioneTeam)
                .Single(p => p.Id == richiesta.AssegnazionePersonaId));
            Assert.Equal(cmd.DipendenteId, assegnazione.DipendenteId);
            Assert.Equal(cmd.Data, assegnazione.AssegnazioneTeam.Data);
        }

        [Fact]
        public async Task Sostituendo_chi_era_entrato_con_una_richiesta_la_si_scollega_e_annullando_si_ricollega()
        {
            var cmd = ComandoDiLongo(new SostituisciPersonaCommand { EsceId = Persona("Longo"), EntraId = Persona("Pini") });

            var esito = await Esegui(s => s.Handle(cmd));
            Assert.Null(RichiestaDiLongo().AssegnazionePersonaId);

            await Esegui(s => s.Handle(ComandoDiLongo(new AnnullaPersonaCommand
            {
                Entrato = esito.Entrato, Uscito = esito.Uscito, RichiestaIds = esito.RichiestaIds
            })));

            Assert.NotNull(RichiestaDiLongo().AssegnazionePersonaId);
        }

        [Fact]
        public async Task Annullando_non_si_ripristinano_richieste_di_un_altro_slot()
        {
            var rimozione = ComandoDiLongo(new RimuoviPersonaCommand { DipendenteId = Persona("Longo") });
            var esito = await Esegui(s => s.Handle(rimozione));
            var annullata = Leggi(c => c.Richieste.First(r => r.Stato == StatoRichiesta.Annullata).Id);
            var altrove = Comando(new RimuoviPersonaCommand { DipendenteId = Persona("Fontana") });
            var uscita = await Esegui(s => s.Handle(altrove));

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Uscito = uscita.Uscito, RichiestaIds = esito.RichiestaIds.Append(annullata).ToList()
            })));

            Assert.Null(RichiestaDiLongo().AssegnazionePersonaId);
            Assert.Equal(StatoRichiesta.Annullata, Leggi(c => c.Richieste.Single(r => r.Id == annullata).Stato));
        }

        [Fact]
        public async Task Senza_la_patente_si_aggiunge_con_anomalia()
        {
            var id = Leggi(c => c.Dipendenti
                .Where(d => d.RuoloPrincipale == Ruolo.Gruista && !d.Patenti.Any(p => p.Tipo == TipoPatente.Gru))
                .Select(d => d.Id)
                .First());
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = id, Ruolo = Ruolo.Gruista }, daOggi: 3);

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Equal("Assegnato come gruista senza patente gru", esito.AnomaliaDiRuolo);
        }

        private List<Avviso> AvvisiDiSlot() => Leggi(c => c.Avvisi
            .Where(a => a.Tipo == TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot)
            .ToList());

        private Guid Capogruppo(string team) => Leggi(c => c.Team.Single(t => t.Nome == team).CapogruppoId.Value);

        [Fact]
        public async Task Aggiungendo_chi_e_di_un_altro_team_si_avvisano_i_due_capigruppo()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Villa"), Ruolo = Ruolo.Operaio });

            var esito = await Esegui(s => s.Handle(cmd));

            var avvisi = AvvisiDiSlot();
            Assert.Equal(2, avvisi.Count);
            var ricevente = avvisi.Single(a => a.CapogruppoId == Capogruppo("Team 2"));
            var origine = avvisi.Single(a => a.CapogruppoId == Capogruppo("Team 3"));
            Assert.Equal("Beatrice Villa (Team 3) lavora con il tuo team", ricevente.Titolo);
            Assert.Equal("Beatrice Villa lavora con il Team 2", origine.Titolo);
            Assert.All(avvisi, a => Assert.False(a.Letto));
            Assert.Equal(avvisi.Select(a => a.Id).Order(), esito.AvvisiIds.Order());
            Assert.Equal(new[] { "A. Conti (Team 2)", "A. Gallo (Team 3)" }, esito.CapigruppoAvvisati.Order());
        }

        [Theory]
        [InlineData("Moro")]
        [InlineData("Pini")]
        public async Task Chi_e_del_team_dello_slot_o_senza_team_non_avvisa_nessuno(string cognome)
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona(cognome), Ruolo = Ruolo.Operaio });

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Empty(AvvisiDiSlot());
            Assert.Empty(esito.AvvisiIds);
            Assert.Empty(esito.CapigruppoAvvisati);
        }

        [Fact]
        public async Task Sostituendo_si_avvisa_solo_se_chi_entra_e_di_un_altro_team()
        {
            var entraDaFuori = Comando(new SostituisciPersonaCommand { EsceId = Persona("Fontana"), EntraId = Persona("Villa") });
            await Esegui(s => s.Handle(entraDaFuori));
            Assert.Equal(2, AvvisiDiSlot().Count);

            // Senza altri turni Riva non ha vincoli violati, che darebbero un avviso a parte.
            SenzaTurni("Riva");

            // Longo è del Team 1 ed è entrato in un turno del Team 2: chi lo sostituisce con un membro non avvisa nessuno.
            var esceDaFuori = ComandoDiLongo(new SostituisciPersonaCommand { EsceId = Persona("Longo"), EntraId = Persona("Riva") });
            var esito = await Esegui(s => s.Handle(esceDaFuori));

            Assert.Equal(2, AvvisiDiSlot().Count);
            Assert.Empty(esito.AvvisiIds);
        }

        [Fact]
        public async Task Il_capogruppo_che_entra_in_un_altro_team_riceve_il_suo_avviso()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Conti"), Ruolo = Ruolo.Operaio }, daOggi: 1, slot: Slot.Dalle12Alle18);

            await Esegui(s => s.Handle(cmd));

            var avvisi = AvvisiDiSlot();
            Assert.Equal("Anna Conti lavora con il Team 3", avvisi.Single(a => a.CapogruppoId == Capogruppo("Team 2")).Titolo);
            Assert.Equal("Anna Conti (Team 2) lavora con il tuo team", avvisi.Single(a => a.CapogruppoId == Capogruppo("Team 3")).Titolo);
        }

        [Fact]
        public async Task Un_comando_rifiutato_non_lascia_avvisi()
        {
            var tutti = Leggi(c => c.Avvisi.Count());
            var cmd = ComandoDiLongo(new AggiungiPersonaCommand { DipendenteId = Persona("Longo"), Ruolo = Ruolo.Gruista });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));

            Assert.Equal(tutti, Leggi(c => c.Avvisi.Count()));
        }

        [Fact]
        public async Task Annullando_si_tolgono_gli_avvisi_dell_aggiunta_e_nessun_altro()
        {
            var tutti = Leggi(c => c.Avvisi.Count());
            var altro = Leggi(c => c.Avvisi.First(a => a.Tipo != TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot).Id);
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Villa"), Ruolo = Ruolo.Operaio });
            var esito = await Esegui(s => s.Handle(cmd));

            // Un id di un altro tipo, come potrebbe mandarlo un client sbagliato, non si cancella.
            var annulla = Comando(new AnnullaPersonaCommand { Entrato = esito.Entrato, AvvisiIds = esito.AvvisiIds.Append(altro).ToList() });
            await Esegui(s => s.Handle(annulla));

            Assert.Empty(AvvisiDiSlot());
            Assert.Equal(tutti, Leggi(c => c.Avvisi.Count()));
            Assert.DoesNotContain((cmd.DipendenteId, Ruolo.Operaio), NelloSlot(cmd));
        }

        [Fact]
        public async Task Annullando_non_si_tolgono_gli_avvisi_di_altri_capigruppo()
        {
            var estraneo = new Avviso
            {
                CapogruppoId = Capogruppo("Team 1"),
                Tipo = TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot,
                Titolo = "Avviso di un altro team",
                Dettaglio = "Non va toccato.",
                Data = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6)
            };
            using (var contesto = ContestoDiTest.Apri(_opzioni))
            {
                contesto.Avvisi.Add(estraneo);
                await contesto.SaveChangesAsync();
            }

            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Villa"), Ruolo = Ruolo.Operaio });
            var esito = await Esegui(s => s.Handle(cmd));
            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Entrato = esito.Entrato, AvvisiIds = esito.AvvisiIds.Append(estraneo.Id).ToList()
            })));

            Assert.Equal(estraneo.Id, Assert.Single(AvvisiDiSlot()).Id);
        }

        [Fact]
        public async Task Annulla_senza_elenchi_di_richieste_e_avvisi_funziona()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio });
            var esito = await Esegui(s => s.Handle(cmd));

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Entrato = esito.Entrato, AvvisiIds = null, RichiestaIds = null
            })));

            Assert.DoesNotContain((cmd.DipendenteId, Ruolo.Operaio), NelloSlot(cmd));
        }

        private List<Avviso> AvvisiDiVincolo() => Leggi(c => c.Avvisi
            .Where(a => a.Tipo == TipoAvvisoInformativo.VincoloContrattualeViolato)
            .ToList());

        private void SenzaTurni(string cognome)
        {
            using var contesto = ContestoDiTest.Apri(_opzioni);
            contesto.AssegnazioniPersone.RemoveRange(contesto.AssegnazioniPersone.Where(p => p.Dipendente.Utente.Cognome == cognome));
            contesto.SaveChanges();
        }

        // Un turno su un'altra barca, per costruire il vincolo.
        private void DaiTurno(string cognome, int daOggi, Slot slot)
        {
            using var contesto = ContestoDiTest.Apri(_opzioni);
            contesto.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                BarcaId = contesto.Barche.Single(b => b.Nome == "Barca B").Id,
                Data = Oggi.AddDays(daOggi),
                Slot = slot,
                TeamId = contesto.Team.Single(t => t.Nome == "Team 5").Id,
                Persone =
                {
                    new AssegnazionePersona
                    {
                        DipendenteId = contesto.Dipendenti.Single(d => d.Utente.Cognome == cognome).Id,
                        Ruolo = Ruolo.Operaio
                    }
                }
            });
            contesto.SaveChanges();
        }

        // Chi ha già lo slot 12-18 e viene messo nel 6-12 fa 12 ore di fila.
        private AggiungiPersonaCommand AggiuntaConVincolo(string cognome)
        {
            SenzaTurni(cognome);
            DaiTurno(cognome, 0, Slot.Dalle12Alle18);
            return Comando(new AggiungiPersonaCommand { DipendenteId = Persona(cognome), Ruolo = Ruolo.Operaio });
        }

        [Fact]
        public async Task Con_un_vincolo_violato_si_avvisa_il_capogruppo_del_team_della_persona()
        {
            var cmd = AggiuntaConVincolo("Villa");

            var esito = await Esegui(s => s.Handle(cmd));

            var avviso = Assert.Single(AvvisiDiVincolo());
            Assert.Equal(Capogruppo("Team 3"), avviso.CapogruppoId);
            Assert.Equal("Beatrice Villa assegnato con un avviso", avviso.Titolo);
            Assert.Equal("Mar 17 nov · Slot 6 – 12 · Barca A. 12 h di lavoro consecutive (17/11 6–12 e 17/11 12–18).", avviso.Dettaglio);
            Assert.Equal($"/Capogruppo/GestioneBarca?barcaId={cmd.BarcaId}", avviso.Link);
            Assert.False(avviso.Letto);
            Assert.Equal(cmd.Istante, avviso.Data);
            Assert.Contains(avviso.Id, esito.AvvisiIds);
            // Il suo capogruppo compare una volta sola anche con due avvisi.
            Assert.Equal(new[] { "A. Conti (Team 2)", "A. Gallo (Team 3)" }, esito.CapigruppoAvvisati.Order());
        }

        [Fact]
        public async Task Anche_chi_e_del_team_dello_slot_fa_avvisare_il_suo_capogruppo()
        {
            var cmd = AggiuntaConVincolo("Moro");

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Equal(Capogruppo("Team 2"), Assert.Single(AvvisiDiVincolo()).CapogruppoId);
            Assert.Equal(new[] { "A. Conti (Team 2)" }, esito.CapigruppoAvvisati);
            Assert.Empty(AvvisiDiSlot());
        }

        [Fact]
        public async Task Piu_vincoli_stanno_in_un_avviso_solo()
        {
            var cmd = AggiuntaConVincolo("Moro");
            DaiTurno("Moro", -1, Slot.Dalle18Alle24);

            await Esegui(s => s.Handle(cmd));

            var avviso = Assert.Single(AvvisiDiVincolo());
            Assert.Equal("Luca Moro assegnato con 2 avvisi", avviso.Titolo);
            Assert.Contains("12 h di lavoro consecutive", avviso.Dettaglio);
            Assert.Contains("Riposo di 6 h", avviso.Dettaglio);
        }

        [Fact]
        public async Task Un_dettaglio_troppo_lungo_si_accorcia()
        {
            var cmd = AggiuntaConVincolo("Moro");
            using (var contesto = ContestoDiTest.Apri(_opzioni))
            {
                contesto.Barche.Single(b => b.Id == cmd.BarcaId).Nome = new string('x', 600);
                contesto.SaveChanges();
            }

            await Esegui(s => s.Handle(cmd));

            var dettaglio = Assert.Single(AvvisiDiVincolo()).Dettaglio;
            Assert.Equal(500, dettaglio.Length);
            Assert.EndsWith("…", dettaglio);
        }

        [Fact]
        public async Task Senza_vincoli_violati_non_c_e_l_avviso()
        {
            SenzaTurni("Moro");

            await Esegui(s => s.Handle(Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Moro"), Ruolo = Ruolo.Operaio })));

            Assert.Empty(AvvisiDiVincolo());
        }

        [Fact]
        public async Task Chi_e_senza_team_non_ha_un_capogruppo_da_avvisare()
        {
            var cmd = AggiuntaConVincolo("Pini");

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.NotEmpty(esito.Avvisi);
            Assert.Empty(AvvisiDiVincolo());
        }

        [Fact]
        public async Task I_comandi_del_capogruppo_non_creano_l_avviso_di_vincolo()
        {
            var cmd = AggiuntaConVincolo("Moro");
            cmd.SoloDelTeam = cmd.TeamAttualeId;

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.NotEmpty(esito.Avvisi);
            Assert.Empty(AvvisiDiVincolo());
            Assert.Empty(esito.CapigruppoAvvisati);
        }

        [Fact]
        public async Task Sostituendo_si_avvisa_per_chi_entra()
        {
            SenzaTurni("Moro");
            DaiTurno("Moro", 0, Slot.Dalle12Alle18);

            var esito = await Esegui(s => s.Handle(Comando(new SostituisciPersonaCommand { EsceId = Persona("Fontana"), EntraId = Persona("Moro") })));

            Assert.Equal("Luca Moro assegnato con un avviso", Assert.Single(AvvisiDiVincolo()).Titolo);
            Assert.Single(esito.AvvisiIds);
        }

        [Fact]
        public async Task Annullando_si_toglie_anche_l_avviso_di_vincolo()
        {
            var cmd = AggiuntaConVincolo("Villa");
            var tutti = Leggi(c => c.Avvisi.Count());
            var esito = await Esegui(s => s.Handle(cmd));

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand { Entrato = esito.Entrato, AvvisiIds = esito.AvvisiIds })));

            Assert.Empty(AvvisiDiVincolo());
            Assert.Equal(tutti, Leggi(c => c.Avvisi.Count()));
        }

        [Fact]
        public async Task Tutti_i_comandi_2_1_attendono_il_gate_e_aggiornano_la_versione_dello_slot()
        {
            var barcaId = Leggi(c => c.Barche.Single(b => b.Nome == "Barca A").Id);
            var data = Oggi.AddDays(1);
            const Slot slot = Slot.Dalle12Alle18;
            var team3Id = Leggi(c => c.Team.Single(t => t.Nome == "Team 3").Id);
            var primoMembro = Leggi(c => c.AssegnazioniPersone
                .Where(p => p.AssegnazioneTeam.BarcaId == barcaId
                    && p.AssegnazioneTeam.Data == data
                    && p.AssegnazioneTeam.Slot == slot)
                .Select(p => p.DipendenteId)
                .First());
            var aggiungi = new AggiungiPersonaCommand
            {
                BarcaId = barcaId, Data = data, Slot = slot, TeamAttualeId = team3Id,
                Oggi = Oggi, Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddHours(-1),
                DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio
            };
            var sostituisci = new SostituisciPersonaCommand
            {
                BarcaId = barcaId, Data = data, Slot = slot, TeamAttualeId = team3Id,
                Oggi = Oggi, Istante = aggiungi.Istante,
                EsceId = primoMembro, EntraId = Persona("Conti")
            };
            var rimuovi = new RimuoviPersonaCommand
            {
                BarcaId = barcaId, Data = data, Slot = slot, TeamAttualeId = team3Id,
                Oggi = Oggi, Istante = aggiungi.Istante,
                DipendenteId = Persona("Pini")
            };

            Task<EsitoPersonaDTO> inAttesa;
            using (await _gate.EntraAsync())
            {
                inAttesa = Esegui(s => s.Handle(aggiungi));
                Assert.False(inAttesa.IsCompleted);
            }
            await inAttesa;

            using (await _gate.EntraAsync())
            {
                inAttesa = Esegui(s => s.Handle(sostituisci));
                Assert.False(inAttesa.IsCompleted);
            }
            var esitoSostituzione = await inAttesa;

            using (await _gate.EntraAsync())
            {
                inAttesa = Esegui(s => s.Handle(rimuovi));
                Assert.False(inAttesa.IsCompleted);
            }
            await inAttesa;

            var annulla = new AnnullaPersonaCommand
            {
                BarcaId = barcaId, Data = data, Slot = slot, TeamAttualeId = team3Id,
                Oggi = Oggi, Istante = aggiungi.Istante,
                Entrato = esitoSostituzione.Entrato, Uscito = esitoSostituzione.Uscito
            };
            await Esegui(s => s.Handle(annulla));

            // Errore prima della scrittura e annullamento vuoto non avanzano la versione.
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                Esegui(s => s.Handle(new AggiungiPersonaCommand
                {
                    BarcaId = barcaId, Data = data, Slot = slot, TeamAttualeId = team3Id,
                    Oggi = Oggi, Istante = aggiungi.Istante,
                    DipendenteId = primoMembro, Ruolo = Ruolo.Operaio
                })));
            await Esegui(s => s.Handle(new AnnullaPersonaCommand
            {
                BarcaId = barcaId, Data = data, Slot = slot, TeamAttualeId = team3Id,
                Oggi = Oggi, Istante = aggiungi.Istante
            }));

            var elimina = new EliminaTeamCommand { TeamId = team3Id, Istante = aggiungi.Istante };
            using (var contesto = ContestoDiTest.Apri(_opzioni))
                await new TeamService(contesto, _gate).Handle(elimina);
            var versione = elimina.Ripristino.Assegnazioni
                .Single(a => a.BarcaId == barcaId && a.Data == data && a.Slot == slot)
                .VersioneDopoEliminazione;
            Assert.Equal(5L, versione);
        }

        [Theory]
        [InlineData("prima della scrittura", 1L)]
        [InlineData("scrittura parziale", 2L)]
        [InlineData("indeterminato", 2L)]
        public async Task La_versione_slot_2_1_riflette_lo_stato_persistito_dopo_errore(string scenario, long versioneAttesa)
        {
            var guasto = new GuastoPersona(scenario);
            using var cache = ContestoDiTest.ConCacheIsolata(guasto);
            var opzioni = cache.Opzioni;
            guasto.Opzioni = opzioni;
            using var seed = ContestoDiTest.ConSeed(opzioni, Oggi);

            var gate = new TeamMutationGate();
            var barcaId = seed.Barche.Single(b => b.Nome == "Barca A").Id;
            var data = Oggi.AddDays(1);
            const Slot slot = Slot.Dalle12Alle18;
            var team3Id = seed.Team.Single(t => t.Nome == "Team 3").Id;
            var esceId = seed.AssegnazioniPersone
                .Where(p => p.AssegnazioneTeam.BarcaId == barcaId
                    && p.AssegnazioneTeam.Data == data
                    && p.AssegnazioneTeam.Slot == slot)
                .Select(p => p.DipendenteId).First();
            var entraId = seed.Dipendenti.Single(d => d.Utente.Cognome == "Pini").Id;

            guasto.Attivo = true;
            await using (var contesto = ContestoDiTest.Apri(opzioni))
            {
                var servizio = new PianificazioneService(contesto, ServiziDiTest.Validazione(contesto),
                    new RichiesteService(contesto, gate), ServiziDiTest.Assenze(contesto), ServiziDiTest.Avvisi(contesto), gate);
                await Assert.ThrowsAsync<DbUpdateException>(() => servizio.Handle(new SostituisciPersonaCommand
                {
                    BarcaId = barcaId, Data = data, Slot = slot, TeamAttualeId = team3Id,
                    Oggi = Oggi, Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddHours(-1),
                    EsceId = esceId, EntraId = entraId
                }));
            }

            Assert.Equal(scenario == "indeterminato", guasto.VerificaFallita);
            var elimina = new EliminaTeamCommand { TeamId = team3Id, Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6) };
            await using (var lettura = ContestoDiTest.Apri(opzioni))
                await new TeamService(lettura, gate).Handle(elimina);
            var versione = elimina.Ripristino.Assegnazioni
                .Single(a => a.BarcaId == barcaId && a.Data == data && a.Slot == slot)
                .VersioneDopoEliminazione;
            Assert.Equal(versioneAttesa, versione);
        }

        private sealed class GuastoPersona(string scenario) : SaveChangesInterceptor, IQueryExpressionInterceptor
        {
            private bool _fallisciLettura;
            private Guid _idContestoScrittura;
            public DbContextOptions<PortPlannerDbContext> Opzioni { get; set; }
            public bool Attivo { get; set; }
            public bool VerificaFallita { get; private set; }

            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                if (!Attivo)
                    return result;

                Attivo = false;
                if (scenario == "scrittura parziale")
                {
                    var rimosso = eventData.Context.ChangeTracker.Entries<AssegnazionePersona>()
                        .Single(e => e.State == EntityState.Deleted).Entity;
                    await using var parziale = ContestoDiTest.Apri(Opzioni);
                    parziale.AssegnazioniPersone.Remove(new AssegnazionePersona { Id = rimosso.Id });
                    await parziale.SaveChangesAsync(cancellationToken);
                }
                if (scenario == "indeterminato")
                {
                    ((MemoryCache)eventData.Context.GetService<IMemoryCache>()).Compact(1);
                    _idContestoScrittura = eventData.Context.ContextId.InstanceId;
                    _fallisciLettura = true;
                }
                throw new DbUpdateException("Guasto di persistenza simulato.");
            }

            public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
            {
                if (_fallisciLettura)
                {
                    _fallisciLettura = false;
                    VerificaFallita = eventData.Context.ContextId.InstanceId != _idContestoScrittura;
                    throw new InvalidOperationException("Lettura dello store non disponibile.");
                }
                return queryExpression;
            }
        }
    }
}
