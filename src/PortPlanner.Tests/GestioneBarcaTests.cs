using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Notifiche;

namespace PortPlanner.Tests
{
    public class GestioneBarcaTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);
        private static readonly DateOnly Giorno = Oggi.AddDays(20);
        private static readonly DateTimeOffset Ora = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
        private const Slot Fascia = Slot.Dalle6Alle12;
        private const Slot AltraFascia = Slot.Dalle12Alle18;
        private readonly DbContextOptions<PortPlannerDbContext> _db = new DbContextOptionsBuilder<PortPlannerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        private readonly Guid _barca;
        private readonly Guid _primo;
        private readonly Guid _secondo;
        private readonly Guid _capo;
        private readonly Guid _altroCapo;

        public GestioneBarcaTests()
        {
            using var db = new PortPlannerDbContext(_db);
            DataGenerator.Initialize(db, Oggi);
            var team = db.Team.OrderBy(t => t.Nome).Take(2).ToArray();
            _primo = team[0].Id;
            _secondo = team[1].Id;
            _capo = team[0].CapogruppoId!.Value;
            _altroCapo = team[1].CapogruppoId!.Value;
            var barca = new Barca { Nome = "Barca R6", SitoId = db.Siti.First().Id, Arrivo = Giorno, Partenza = Giorno.AddDays(1) };
            db.Barche.Add(barca);
            db.SaveChanges();
            _barca = barca.Id;
        }

        private async Task<T> Esegui<T>(Func<PianificazioneService, Task<T>> esegui)
        {
            using var db = new PortPlannerDbContext(_db);
            return await esegui(ServiziDiTest.Pianificazione(db));
        }

        private Task<GestioneBarcaDTO> Scheda() => Esegui(s => s.Query(new GestioneBarcaQuery
        {
            BarcaId = _barca,
            Istante = Ora
        }));

        private async Task<GestisciBarcaCommand> Modifica(AzioneGestioneBarca azione, Slot? slot = null, Guid? team = null) =>
            new GestisciBarcaCommand
            {
                BarcaId = _barca,
                Versione = (await Scheda()).Versione,
                Azione = azione,
                Data = Giorno,
                Slot = slot,
                NuovoTeamId = team,
                Oggi = Oggi,
                Istante = Ora
            };

        private static AnteprimaGestioneBarcaQuery Anteprima(GestisciBarcaCommand c) => new()
        {
            BarcaId = c.BarcaId, Versione = c.Versione, Azione = c.Azione, Data = c.Data, Slot = c.Slot,
            NuovoTeamId = c.NuovoTeamId, Oggi = c.Oggi, Istante = c.Istante
        };

        private async Task<EsitoGestioneBarcaDTO> Gestore(Guid team)
        {
            var cmd = await Modifica(AzioneGestioneBarca.CambiaGestore, team: team);
            return await Esegui(s => s.Handle(cmd));
        }

        private async Task<ScegliSlotBarcaCommand> Scelta(Slot fascia = Fascia) =>
            new ScegliSlotBarcaCommand
            {
                BarcaId = _barca,
                Versione = (await Scheda()).Versione,
                Data = Giorno,
                Slot = fascia,
                TeamId = _primo,
                CapogruppoId = _capo,
                Oggi = Oggi,
                Istante = Ora
            };

        private Task<bool> Annulla(EsitoGestioneBarcaDTO esito, DateTimeOffset? istante = null) => Esegui(async s =>
        {
            esito.Annulla.Oggi = Oggi;
            esito.Annulla.Istante = istante ?? Ora;
            await s.Handle(esito.Annulla);
            return true;
        });

        [Fact]
        public async Task Prima_assegnazione_immediata_con_avviso_e_annullamento()
        {
            var cmd = await Modifica(AzioneGestioneBarca.CambiaGestore, team: _primo);
            Assert.False((await Esegui(s => s.Query(Anteprima(cmd)))).Conferma);
            var esito = await Esegui(s => s.Handle(cmd));
            Assert.Equal(_primo, (await Scheda()).Gestore.Id);
            using var db = new PortPlannerDbContext(_db);
            var avviso = Assert.Single(db.Avvisi.Where(a => esito.Annulla.Avvisi.Contains(a.Id)));
            Assert.Equal(TipoAvvisoInformativo.TeamGestoreAssegnato, avviso.Tipo);
            Assert.Equal(_capo, avviso.CapogruppoId);
            Assert.Contains(_barca.ToString(), avviso.Link);
            await Annulla(esito);
            Assert.Null((await Scheda()).Gestore);
            Assert.False(db.Avvisi.Any(a => a.Id == avviso.Id));
        }

        [Theory]
        [InlineData(false, 2)]
        [InlineData(true, 1)]
        public async Task Cambio_gestore_conferma_e_conserva_blocchi_e_turni_imposti(bool stessoCapo, int avvisi)
        {
            await Gestore(_primo);
            if (stessoCapo)
            {
                using var modifica = new PortPlannerDbContext(_db);
                modifica.Team.Single(t => t.Id == _secondo).CapogruppoId = _capo;
                modifica.SaveChanges();
            }

            var scelta = await Scelta();
            await Esegui(s => s.Handle(scelta));
            var blocca = await Modifica(AzioneGestioneBarca.Blocca, AltraFascia);
            await Esegui(s => s.Handle(blocca));
            await Esegui(s => s.Handle(new AssegnaTeamCommand
            {
                BarcaId = _barca, TeamId = _primo, Data = Giorno, Slot = AltraFascia, Oggi = Oggi, Istante = Ora
            }));
            var cmd = await Modifica(AzioneGestioneBarca.CambiaGestore, team: _secondo);
            var anteprima = await Esegui(s => s.Query(Anteprima(cmd)));
            Assert.True(anteprima.Conferma);
            Assert.Equal(new[] { Fascia }, anteprima.SlotTolti);
            Assert.Equal(1, anteprima.Imposti);
            Assert.Equal(avvisi, anteprima.Avvisati);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));
            cmd.Confermato = true;
            var esito = await Esegui(s => s.Handle(cmd));
            var scheda = await Scheda();
            Assert.Equal(_secondo, scheda.Gestore.Id);
            Assert.Null(scheda.Giorni[0].Celle[(int)Fascia].Origine);
            Assert.True(scheda.Giorni[0].Celle[(int)AltraFascia].Bloccata);
            Assert.Equal(OrigineAssegnazione.Supervisore, scheda.Giorni[0].Celle[(int)AltraFascia].Origine);
            using var db = new PortPlannerDbContext(_db);
            var tipi = db.Avvisi.Where(a => esito.Annulla.Avvisi.Contains(a.Id)).Select(a => a.Tipo).ToArray();
            Assert.Equal(avvisi, tipi.Length);
            Assert.Contains(TipoAvvisoInformativo.TeamGestoreAssegnato, tipi);
            Assert.Equal(!stessoCapo, tipi.Contains(TipoAvvisoInformativo.TeamGestoreRimosso));

            await Annulla(esito);
            scheda = await Scheda();
            Assert.Equal(_primo, scheda.Gestore.Id);
            Assert.Equal(OrigineAssegnazione.Capogruppo, scheda.Giorni[0].Celle[(int)Fascia].Origine);
            Assert.True(scheda.Giorni[0].Celle[(int)AltraFascia].Bloccata);
            Assert.False(db.Avvisi.Any(a => esito.Annulla.Avvisi.Contains(a.Id)));
        }

        [Fact]
        public async Task Blocco_singolo_e_giorno_parziale_si_ripristinano_con_undo()
        {
            await Gestore(_primo);
            var blocco = await Modifica(AzioneGestioneBarca.Blocca, Fascia);
            var singolo = await Esegui(s => s.Handle(blocco));
            Assert.Equal(1, (await Scheda()).SlotNonLavorativi);
            await Annulla(singolo);
            Assert.Equal(0, (await Scheda()).SlotNonLavorativi);

            blocco = await Modifica(AzioneGestioneBarca.Blocca, Fascia);
            await Esegui(s => s.Handle(blocco));
            var sblocco = await Modifica(AzioneGestioneBarca.Ripristina, Fascia);
            var singoloRipristinato = await Esegui(s => s.Handle(sblocco));
            Assert.Equal(0, (await Scheda()).SlotNonLavorativi);
            await Annulla(singoloRipristinato);

            var giorno = await Modifica(AzioneGestioneBarca.Blocca);
            Assert.False((await Esegui(s => s.Query(Anteprima(giorno)))).Conferma);
            var intero = await Esegui(s => s.Handle(giorno));
            Assert.Equal(4, (await Scheda()).SlotNonLavorativi);
            await Annulla(intero);
            Assert.Equal(1, (await Scheda()).SlotNonLavorativi);
            giorno = await Modifica(AzioneGestioneBarca.Blocca);
            await Esegui(s => s.Handle(giorno));

            var cmd = await Modifica(AzioneGestioneBarca.Ripristina);
            var ripristino = await Esegui(s => s.Handle(cmd));
            Assert.Equal(0, (await Scheda()).SlotNonLavorativi);
            await Annulla(ripristino);
            Assert.Equal(4, (await Scheda()).SlotNonLavorativi);
        }

        [Fact]
        public async Task Blocco_barca_notifica_i_membri_del_turno_e_annulla_le_notifiche_non_lette()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            using var db = new PortPlannerDbContext(_db);
            var dipendenteIds = db.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.AssegnazioneTeam.BarcaId == _barca && p.AssegnazioneTeam.Slot == Fascia)
                .Select(p => p.DipendenteId)
                .ToHashSet();

            Assert.NotEmpty(dipendenteIds);

            var blocco = await Modifica(AzioneGestioneBarca.Blocca, Fascia);
            Assert.True((await Esegui(s => s.Query(Anteprima(blocco)))).Conferma);
            blocco.Confermato = true;
            var esito = await Esegui(s => s.Handle(blocco));
            var notifiche = db.Notifiche.AsNoTracking()
                .Where(n => dipendenteIds.Contains(n.DipendenteId) && n.Tipo == TipoNotifica.TurnoRimosso)
                .ToList();

            Assert.Equal(dipendenteIds, notifiche.Select(n => n.DipendenteId).ToHashSet());
            Assert.All(notifiche, n => Assert.Equal(Ora, n.Data));
            Assert.Equal(dipendenteIds, esito.NotifichePerDipendente.Keys.ToHashSet());
            await Annulla(esito);
            Assert.Empty(db.Notifiche.AsNoTracking()
                .Where(n => dipendenteIds.Contains(n.DipendenteId) && n.Tipo == TipoNotifica.TurnoRimosso));
        }

        [Fact]
        public async Task Cambiando_gestore_notifica_i_membri_dei_turni_tolti_e_annullando_le_notifiche_non_lette()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            using var db = new PortPlannerDbContext(_db);
            var dipendenteIds = db.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.AssegnazioneTeam.BarcaId == _barca && p.AssegnazioneTeam.Slot == Fascia)
                .Select(p => p.DipendenteId)
                .ToHashSet();
            Assert.NotEmpty(dipendenteIds);

            var cambio = await Modifica(AzioneGestioneBarca.CambiaGestore, team: _secondo);
            cambio.Confermato = true;
            var esito = await Esegui(s => s.Handle(cambio));
            var notifiche = db.Notifiche.AsNoTracking()
                .Where(n => dipendenteIds.Contains(n.DipendenteId) && n.Tipo == TipoNotifica.TurnoRimosso)
                .ToList();

            Assert.Equal(dipendenteIds, notifiche.Select(n => n.DipendenteId).ToHashSet());
            Assert.Equal(dipendenteIds, esito.NotifichePerDipendente.Keys.ToHashSet());
            await Annulla(esito);
            Assert.Empty(db.Notifiche.AsNoTracking()
                .Where(n => dipendenteIds.Contains(n.DipendenteId) && n.Tipo == TipoNotifica.TurnoRimosso));
        }

        [Theory]
        [InlineData(false, StatoRichiesta.InAttesa)]
        [InlineData(true, StatoRichiesta.Annullata)]
        public async Task Blocco_con_scelte_tocca_solo_i_turni_del_capogruppo_e_ripristina_le_richieste(
            bool iniziatoAlRipristino, StatoRichiesta statoAtteso)
        {
            await Gestore(_primo);
            var scelta = await Scelta();
            await Esegui(s => s.Handle(scelta));
            await Esegui(s => s.Handle(new AssegnaTeamCommand
            {
                BarcaId = _barca, TeamId = _secondo, Data = Giorno, Slot = AltraFascia, Oggi = Oggi, Istante = Ora
            }));

            using var db = new PortPlannerDbContext(_db);
            var persona = db.AssegnazioniPersone.First(p => p.AssegnazioneTeam.BarcaId == _barca && p.AssegnazioneTeam.Slot == Fascia);
            var utente = db.Utenti.First().Id;
            Richiesta Richiesta(StatoRichiesta stato, Guid? assegnazione) => new()
            {
                BarcaId = _barca, Data = Giorno, Slot = Fascia, TeamRichiedenteId = _primo, TeamRichiedenteNomeStorico = "Team 1",
                DipendenteId = persona.DipendenteId, RichiedenteId = utente, DestinatarioId = utente, Stato = stato,
                AssegnazionePersonaId = assegnazione
            };
            var pendente = Richiesta(StatoRichiesta.InAttesa, null);
            var accettata = Richiesta(StatoRichiesta.Accettata, persona.Id);
            db.Richieste.AddRange(pendente, accettata);
            db.SaveChanges();

            var cmd = await Modifica(AzioneGestioneBarca.Blocca);
            var anteprima = await Esegui(s => s.Query(Anteprima(cmd)));
            Assert.True(anteprima.Conferma);
            Assert.Equal(new[] { Fascia }, anteprima.SlotTolti);
            Assert.Equal(1, anteprima.Pendenti);
            Assert.Equal(1, anteprima.Accettate);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));
            cmd.Confermato = true;
            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Equal(4, db.SlotNonLavorativi.Count(b => b.BarcaId == _barca));
            Assert.Equal(OrigineAssegnazione.Supervisore, db.AssegnazioniTeam.Single(t => t.BarcaId == _barca).Origine);
            Assert.Contains(db.Avvisi, a => esito.Annulla.Avvisi.Contains(a.Id) && a.CapogruppoId == _capo);
            Assert.Equal(StatoRichiesta.Annullata, db.Richieste.AsNoTracking().Single(r => r.Id == pendente.Id).Stato);
            var storico = db.Richieste.AsNoTracking().Single(r => r.Id == accettata.Id);
            Assert.Equal(StatoRichiesta.Accettata, storico.Stato);
            Assert.Null(storico.AssegnazionePersonaId);
            Assert.Equal(persona.Id, storico.AssegnazionePersonaIdStorico);

            await Annulla(esito, iniziatoAlRipristino ? RichiesteTempo.InizioSlot(Giorno, Fascia) : Ora);
            Assert.False(db.SlotNonLavorativi.Any(b => b.BarcaId == _barca));
            Assert.Equal(statoAtteso, db.Richieste.AsNoTracking().Single(r => r.Id == pendente.Id).Stato);
            var ripristinata = db.Richieste.AsNoTracking().Include(r => r.AssegnazionePersona).Single(r => r.Id == accettata.Id);
            Assert.Equal(persona.DipendenteId, ripristinata.AssegnazionePersona.DipendenteId);
            Assert.Equal(persona.Ruolo, ripristinata.AssegnazionePersona.Ruolo);
            Assert.False(db.Avvisi.Any(a => esito.Annulla.Avvisi.Contains(a.Id)));
        }

        [Fact]
        public async Task Pendenti_non_mostra_richieste_con_slot_gia_iniziato()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));

            using var db = new PortPlannerDbContext(_db);
            var persona = db.AssegnazioniPersone
                .First(p => p.AssegnazioneTeam.BarcaId == _barca && p.AssegnazioneTeam.Slot == Fascia);
            var supervisore = db.Utenti.First(u => u.IsSupervisore);
            db.Richieste.Add(new Richiesta
            {
                BarcaId = _barca,
                Data = Giorno,
                Slot = Fascia,
                Ruolo = persona.Ruolo,
                DipendenteId = persona.DipendenteId,
                TeamRichiedenteId = _primo,
                TeamRichiedenteIdStorico = _primo,
                TeamRichiedenteNomeStorico = "Team 1",
                RichiedenteId = supervisore.Id,
                DestinatarioId = supervisore.Id,
                Stato = StatoRichiesta.InAttesa
            });
            await db.SaveChangesAsync();

            var cmd = await Modifica(AzioneGestioneBarca.Blocca, Fascia);
            cmd.Istante = RichiesteTempo.InizioSlot(Giorno, Fascia);
            var anteprima = await Esegui(s => s.Query(Anteprima(cmd)));

            Assert.Equal(0, anteprima.Pendenti);
        }

        [Fact]
        public async Task La_scelta_notifica_ogni_ingresso_e_annulla_solo_le_notifiche_di_quello_slot()
        {
            await Gestore(_primo);
            var istante = RichiesteTempo.InizioSlot(Giorno, Fascia).AddMinutes(-20);
            var cmd = await Scelta();
            cmd.Istante = istante;
            var esito = await Esegui(s => s.Handle(cmd));
            using var db = new PortPlannerDbContext(_db);
            var persone = db.AssegnazioniPersone.Where(p => p.AssegnazioneTeam.BarcaId == _barca).ToList();
            var ingressi = db.Notifiche.Where(n => n.BarcaTurnoId == _barca).ToList();
            Assert.True(persone.Count > 1);
            Assert.Equal(persone.Count, ingressi.Count);
            var prima = Assert.Single(esito.Annulla.Slot);
            Assert.Null(prima.Turno);
            foreach (var persona in persone)
            {
                Assert.Equal(istante, persona.AssegnatoIl);
                var ingresso = Assert.Single(ingressi, n => n.DipendenteId == persona.DipendenteId);
                Assert.Contains(ingresso.Id, prima.NotificaIds);
                Assert.Equal(ingresso.Id, Assert.Single(esito.NotifichePerDipendente[persona.DipendenteId]));
                Assert.Equal(TipoNotifica.NuovoTurno, ingresso.Tipo);
                Assert.Equal(istante, ingresso.Data);
                Assert.Equal(Giorno, ingresso.GiornoTurno);
                Assert.Equal(Fascia, ingresso.SlotTurno);
                Assert.EndsWith("Preavviso breve", ingresso.Dettaglio);
            }

            var letta = ingressi.First();
            letta.Letto = true;
            await db.SaveChangesAsync();
            esito.Annulla.Oggi = Oggi;
            esito.Annulla.Istante = istante.AddMinutes(1);
            var eventi = await Esegui(s => s.Handle(esito.Annulla));
            Assert.Equal(persone.Count, eventi.Count);
            Assert.Equal(letta.Id, Assert.Single(db.Notifiche.Where(n => n.BarcaTurnoId == _barca)).Id);
            var correzione = Assert.Single(db.Notifiche.Where(n => n.Tipo == TipoNotifica.TurnoRimosso));
            Assert.Equal(letta.DipendenteId, correzione.DipendenteId);
            Assert.Contains(correzione.Id, eventi[letta.DipendenteId]);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Annulla(esito, istante.AddMinutes(2)));
            Assert.Single(db.Notifiche.Where(n => n.Tipo == TipoNotifica.TurnoRimosso));
        }

        [Fact]
        public async Task Seleziona_e_deseleziona_con_undo_e_regole_della_home()
        {
            await Gestore(_primo);
            using var db = new PortPlannerDbContext(_db);
            var scheda = await Scheda();
            var daPianificare = await Esegui(s => s.Query(new HomeCapogruppoQuery { Oggi = Oggi, Istante = Ora, TeamId = _primo, Giorni = 7 }));
            Assert.Equal(scheda.SlotDaScegliere, daPianificare.DaPianificare.Single(b => b.BarcaId == _barca).SlotDaScegliere);
            var cmd = await Scelta();
            var esito = await Esegui(s => s.Handle(cmd));
            Assert.True(esito.Aggiunto);
            var turno = db.AssegnazioniTeam.Include(t => t.Persone).Single(t => t.BarcaId == _barca);
            Assert.Equal(OrigineAssegnazione.Capogruppo, turno.Origine);
            Assert.Equal(db.Dipendenti.Count(d => d.TeamId == _primo), turno.Persone.Count);
            await Annulla(esito);
            Assert.False(db.AssegnazioniTeam.Any(t => t.BarcaId == _barca));

            cmd = await Scelta();
            await Esegui(s => s.Handle(cmd));
            cmd = await Scelta();
            var rimosso = await Esegui(s => s.Handle(cmd));
            Assert.False(rimosso.Aggiunto);
            Assert.False(db.AssegnazioniTeam.Any(t => t.BarcaId == _barca));
            var ids = Assert.Single(rimosso.Annulla.Slot).NotificaIds;
            Assert.Equal(turno.Persone.Count, ids.Count);
            Assert.Equal(ids.Count, db.Notifiche.Count(n => ids.Contains(n.Id) && n.Tipo == TipoNotifica.TurnoRimosso));
            await Annulla(rimosso, Ora.AddMinutes(5));
            Assert.False(db.Notifiche.Any(n => ids.Contains(n.Id)));
            Assert.All(db.AssegnazioniPersone.AsNoTracking().Where(p => p.AssegnazioneTeam.BarcaId == _barca),
                p => Assert.Equal(Ora, p.AssegnatoIl));
            Assert.True(db.AssegnazioniTeam.Any(t => t.BarcaId == _barca));
        }

        [Fact]
        public async Task Undo_cambio_gestore_rifiutato_dopo_il_trasferimento_di_un_membro_del_turno()
        {
            await Gestore(_primo);
            var scelta = await Scelta();
            await Esegui(s => s.Handle(scelta));
            var cambio = await Modifica(AzioneGestioneBarca.CambiaGestore, team: _secondo);
            cambio.Confermato = true;
            var esito = await Esegui(s => s.Handle(cambio));

            var membro = esito.Annulla.Slot.Single().Turno.Persone.First(p => p.DipendenteId != _capo);
            await TrasferisciMembro(membro.DipendenteId);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Annulla(esito));

            Assert.Equal(_secondo, (await Scheda()).Gestore.Id);
            using var db = new PortPlannerDbContext(_db);
            Assert.False(db.AssegnazioniTeam.Any(t => t.BarcaId == _barca));
            Assert.All(esito.Annulla.Avvisi, id => Assert.True(db.Avvisi.Any(a => a.Id == id)));
        }

        [Fact]
        public async Task Undo_della_deselezione_rifiutato_dopo_il_trasferimento_di_un_membro_del_turno()
        {
            await Gestore(_primo);
            var scelta = await Scelta();
            await Esegui(s => s.Handle(scelta));
            var deselezione = await Scelta();
            var esito = await Esegui(s => s.Handle(deselezione));

            var membro = esito.Annulla.Slot.Single().Turno.Persone.First(p => p.DipendenteId != _capo);
            await TrasferisciMembro(membro.DipendenteId);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Annulla(esito));

            Assert.Equal(_primo, (await Scheda()).Gestore.Id);
            using var db = new PortPlannerDbContext(_db);
            Assert.False(db.AssegnazioniTeam.Any(t => t.BarcaId == _barca));
        }

        private async Task TrasferisciMembro(Guid dipendenteId)
        {
            using var db = new PortPlannerDbContext(_db);
            await new TeamService(db).Handle(new ModificaAppartenenzaTeamCommand
            {
                DipendenteId = dipendenteId, ProvenienzaId = _primo, DestinazioneId = _secondo,
                Confermata = true, Istante = Ora
            });
        }

        // Il supervisore aggiunge al turno scelto dal capogruppo una persona del secondo team (come fa una richiesta accettata).
        private async Task<Guid> AggiungiDaAltroTeam(bool senzaTeam = false)
        {
            Guid altro;
            using (var db = new PortPlannerDbContext(_db))
            {
                altro = db.Dipendenti.Where(d => d.TeamId == _secondo && d.Id != _altroCapo).Select(d => d.Id).First();
                if (senzaTeam)
                {
                    db.Dipendenti.Single(d => d.Id == altro).TeamId = null;
                    db.SaveChanges();
                }
            }

            await Esegui(s => s.Handle(new AggiungiPersonaCommand
            {
                BarcaId = _barca, Data = Giorno, Slot = Fascia, TeamAttualeId = _primo, Oggi = Oggi, Istante = Ora,
                DipendenteId = altro, Ruolo = Ruolo.Operaio
            }));
            return altro;
        }

        private DateTimeOffset? DataAssegnazione(Guid id)
        {
            using var db = new PortPlannerDbContext(_db);
            return db.AssegnazioniPersone.Single(p => p.DipendenteId == id && p.AssegnazioneTeam.BarcaId == _barca
                && p.AssegnazioneTeam.Data == Giorno && p.AssegnazioneTeam.Slot == Fascia).AssegnatoIl;
        }

        private bool NelTurno(Guid dipendenteId)
        {
            using var db = new PortPlannerDbContext(_db);
            return db.AssegnazioniPersone.AsNoTracking().Any(p => p.DipendenteId == dipendenteId
                && p.AssegnazioneTeam.BarcaId == _barca && p.AssegnazioneTeam.Slot == Fascia);
        }

        private async Task<EsitoGestioneBarcaDTO> BloccaFascia()
        {
            var cmd = await Modifica(AzioneGestioneBarca.Blocca, Fascia);
            cmd.Confermato = true;
            return await Esegui(s => s.Handle(cmd));
        }

        [Fact]
        public async Task Annullando_il_blocco_una_persona_storica_resta_senza_data()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            using var db = new PortPlannerDbContext(_db);
            var persona = db.AssegnazioniPersone.First(p => p.AssegnazioneTeam.BarcaId == _barca);
            persona.AssegnatoIl = null;
            await db.SaveChangesAsync();

            var esito = await BloccaFascia();
            await Annulla(esito, Ora.AddHours(1));

            Assert.True(NelTurno(persona.DipendenteId));
            Assert.Null(DataAssegnazione(persona.DipendenteId));
        }

        [Fact]
        public async Task Annullando_il_blocco_torna_anche_chi_e_di_un_altro_team()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            using (var db = new PortPlannerDbContext(_db))
            {
                var scelti = db.AssegnazioniPersone.Where(p => p.AssegnazioneTeam.BarcaId == _barca
                    && p.AssegnazioneTeam.Data == Giorno && p.AssegnazioneTeam.Slot == Fascia).ToList();
                Assert.NotEmpty(scelti);
                Assert.All(scelti, p => Assert.Equal(Ora, p.AssegnatoIl));
            }
            var altro = await AggiungiDaAltroTeam();

            var esito = await BloccaFascia();
            Assert.False(NelTurno(altro));
            Assert.Contains(altro, esito.Annulla.Slot.Single().PersoneDaFuori);
            await Annulla(esito, Ora.AddHours(1));

            Assert.True(NelTurno(altro));
            Assert.Equal(Ora, DataAssegnazione(altro));
        }

        [Fact]
        public async Task Annullando_il_cambio_gestore_torna_anche_chi_e_di_un_altro_team()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            var altro = await AggiungiDaAltroTeam();

            var cambio = await Modifica(AzioneGestioneBarca.CambiaGestore, team: _secondo);
            cambio.Confermato = true;
            var esito = await Esegui(s => s.Handle(cambio));
            Assert.False(NelTurno(altro));
            await Annulla(esito, Ora.AddHours(1));

            Assert.True(NelTurno(altro));
            Assert.Equal(Ora, DataAssegnazione(altro));
            Assert.Equal(_primo, (await Scheda()).Gestore.Id);
        }

        [Fact]
        public async Task Annullando_la_deselezione_torna_anche_chi_e_di_un_altro_team()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            var altro = await AggiungiDaAltroTeam();

            var esito = await Esegui(async s => await s.Handle(await Scelta()));
            Assert.False(NelTurno(altro));
            await Annulla(esito, Ora.AddHours(1));

            Assert.True(NelTurno(altro));
            Assert.Equal(Ora, DataAssegnazione(altro));
        }

        [Fact]
        public async Task Annullando_il_blocco_torna_anche_chi_non_ha_un_team()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            var senzaTeam = await AggiungiDaAltroTeam(senzaTeam: true);

            var esito = await BloccaFascia();
            Assert.Contains(senzaTeam, esito.Annulla.Slot.Single().PersoneDaFuori);
            await Annulla(esito, Ora.AddHours(1));

            Assert.True(NelTurno(senzaTeam));
        }

        [Fact]
        public async Task Annullando_il_blocco_la_richiesta_accettata_di_chi_e_di_un_altro_team_torna_collegata()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            var altro = await AggiungiDaAltroTeam();
            using var db = new PortPlannerDbContext(_db);
            var persona = db.AssegnazioniPersone.First(p => p.DipendenteId == altro && p.AssegnazioneTeam.BarcaId == _barca);
            var utente = db.Utenti.First().Id;
            var accettata = new Richiesta
            {
                BarcaId = _barca, Data = Giorno, Slot = Fascia, TeamRichiedenteId = _primo, TeamRichiedenteNomeStorico = "Team 1",
                DipendenteId = altro, RichiedenteId = utente, DestinatarioId = utente, Stato = StatoRichiesta.Accettata,
                AssegnazionePersonaId = persona.Id
            };
            db.Richieste.Add(accettata);
            db.SaveChanges();

            var esito = await BloccaFascia();
            var scollegata = db.Richieste.AsNoTracking().Single(r => r.Id == accettata.Id);
            Assert.Equal(StatoRichiesta.Accettata, scollegata.Stato);
            Assert.Null(scollegata.AssegnazionePersonaId);
            Assert.Contains(accettata.Id, esito.Annulla.Slot.Single().Richieste);
            await Annulla(esito, Ora.AddHours(1));

            var ripristinata = db.Richieste.AsNoTracking().Single(r => r.Id == accettata.Id);
            var nuova = db.AssegnazioniPersone.AsNoTracking().Single(p => p.DipendenteId == altro && p.AssegnazioneTeam.BarcaId == _barca);
            Assert.Equal(StatoRichiesta.Accettata, ripristinata.Stato);
            Assert.NotEqual(persona.Id, nuova.Id);
            Assert.Equal(Ora, nuova.AssegnatoIl);
            Assert.Equal(nuova.Id, ripristinata.AssegnazionePersonaId);
        }

        [Fact]
        public async Task Undo_del_blocco_rifiutato_se_chi_era_del_team_e_stato_spostato_dopo()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            await AggiungiDaAltroTeam();

            var esito = await BloccaFascia();
            var membro = esito.Annulla.Slot.Single().Turno.Persone.First(p => p.DipendenteId != _capo && !esito.Annulla.Slot.Single().PersoneDaFuori.Contains(p.DipendenteId));
            await TrasferisciMembro(membro.DipendenteId);

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Annulla(esito));
            Assert.Contains("non è più nel team", errore.Message);
            Assert.True((await Scheda()).Gestore.Id == _primo);
        }

        [Fact]
        public async Task Undo_del_blocco_rifiutato_se_chi_e_da_fuori_lavora_su_un_altro_sito()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            var altro = await AggiungiDaAltroTeam();
            var esito = await BloccaFascia();

            using (var db = new PortPlannerDbContext(_db))
            {
                var altraBarca = new Barca { Nome = "Altra barca", SitoId = db.Siti.First().Id, Arrivo = Giorno, Partenza = Giorno.AddDays(1) };
                db.Barche.Add(altraBarca);
                db.SaveChanges();
                await Esegui(s => s.Handle(new AssegnaTeamCommand
                {
                    BarcaId = altraBarca.Id, TeamId = _secondo, Data = Giorno, Slot = Fascia, Oggi = Oggi, Istante = Ora
                }));
                Assert.True(db.AssegnazioniPersone.Any(p => p.DipendenteId == altro && p.AssegnazioneTeam.BarcaId == altraBarca.Id));
            }

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Annulla(esito));
            Assert.Contains("lavora su", errore.Message);
            Assert.False(NelTurno(altro));
        }

        [Fact]
        public async Task Undo_del_blocco_rifiutato_se_la_persona_non_esiste_piu()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            var altro = await AggiungiDaAltroTeam();
            var esito = await BloccaFascia();

            using (var db = new PortPlannerDbContext(_db))
            {
                db.Dipendenti.Remove(db.Dipendenti.Single(d => d.Id == altro));
                db.SaveChanges();
            }

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Annulla(esito));
            Assert.Contains("non esiste più", errore.Message);
        }

        [Fact]
        public async Task Undo_del_blocco_rifiutato_se_il_team_e_stato_archiviato()
        {
            await Gestore(_primo);
            await Esegui(async s => await s.Handle(await Scelta()));
            var altroDalBlocco = await AggiungiDaAltroTeam();
            var esito = await BloccaFascia();

            using (var db = new PortPlannerDbContext(_db))
            {
                db.Team.Single(t => t.Id == _primo).DataArchiviazione = Ora;
                db.SaveChanges();
            }

            // Archiviare il team cambia la versione della barca: ferma l'annullamento prima del controllo sul turno.
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Annulla(esito));
            Assert.False(NelTurno(altroDalBlocco));
        }

        [Fact]
        public async Task La_scelta_esclude_membri_assenti_con_contratto_scaduto_o_occupati_altrove()
        {
            await Gestore(_primo);
            using var db = new PortPlannerDbContext(_db);
            var membri = db.Dipendenti.Where(d => d.TeamId == _primo).OrderBy(d => d.Id).ToArray();
            db.Assenze.Add(new Assenza
            {
                DipendenteId = membri[0].Id, Dal = Giorno, Al = Giorno, Tipo = TipoAssenza.Permesso, Stato = StatoAssenza.Approvata
            });
            membri[1].DataFineContratto = Giorno.AddDays(-1);
            var altroSito = db.Siti.First(s => s.Id != db.Barche.Single(b => b.Id == _barca).SitoId);
            var altraBarca = new Barca { Nome = "Barca occupata", SitoId = altroSito.Id, Arrivo = Giorno, Partenza = Giorno };
            db.Barche.Add(altraBarca);
            db.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                Barca = altraBarca, TeamId = _primo, Data = Giorno, Slot = Fascia,
                Persone = { new AssegnazionePersona { DipendenteId = membri[2].Id, Ruolo = membri[2].RuoloPrincipale } }
            });
            db.SaveChanges();

            var cmd = await Scelta();
            await Esegui(s => s.Handle(cmd));
            var assegnati = db.AssegnazioniPersone.Where(p => p.AssegnazioneTeam.BarcaId == _barca)
                .Select(p => new { p.DipendenteId, p.Ruolo }).OrderBy(p => p.DipendenteId).ToArray();
            Assert.Equal(assegnati.Select(p => p.DipendenteId), db.Notifiche.Where(n => n.BarcaTurnoId == _barca)
                .Select(n => n.DipendenteId).OrderBy(id => id).ToArray());
            Assert.Equal(membri.Skip(3).Select(d => new { DipendenteId = d.Id, Ruolo = d.RuoloPrincipale }), assegnati);
        }

        [Theory]
        [InlineData("bloccato")]
        [InlineData("iniziato")]
        [InlineData("supervisore")]
        [InlineData("altro team")]
        [InlineData("altro capogruppo")]
        [InlineData("archiviato")]
        [InlineData("fuori permanenza")]
        public async Task Il_capogruppo_rifiuta_gli_slot_non_disponibili(string caso)
        {
            await Gestore(_primo);
            if (caso == "bloccato")
            {
                var blocco = await Modifica(AzioneGestioneBarca.Blocca, Fascia);
                await Esegui(s => s.Handle(blocco));
            }
            if (caso is "supervisore" or "altro team")
                await Esegui(s => s.Handle(new AssegnaTeamCommand
                {
                    BarcaId = _barca, TeamId = caso == "supervisore" ? _primo : _secondo,
                    Data = Giorno, Slot = Fascia, Oggi = Oggi, Istante = Ora
                }));
            if (caso == "archiviato")
            {
                using var db = new PortPlannerDbContext(_db);
                db.Team.Single(t => t.Id == _primo).DataArchiviazione = Ora;
                db.SaveChanges();
            }
            var cmd = await Scelta();
            switch (caso)
            {
                case "iniziato":
                    cmd.Istante = RichiesteTempo.InizioSlot(Giorno, Fascia);
                    break;
                case "altro capogruppo":
                    cmd.TeamId = _secondo;
                    cmd.CapogruppoId = _altroCapo;
                    break;
                case "fuori permanenza":
                    cmd.Data = Giorno.AddDays(-1);
                    break;
            }
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));
        }

        [Fact]
        public async Task Scelte_concorrenti_sullo_stesso_slot_non_si_sovrascrivono()
        {
            await Gestore(_primo);
            var cmd = await Scelta();
            var esiti = await Task.WhenAll(
                Record.ExceptionAsync(() => Esegui(s => s.Handle(cmd))),
                Record.ExceptionAsync(() => Esegui(s => s.Handle(cmd))));
            Assert.Single(esiti, errore => errore == null);
            Assert.IsType<OperazioneNonConsentitaException>(Assert.Single(esiti, errore => errore != null));
            Assert.Equal(1, (await Scheda()).SlotScelti);
        }

        [Fact]
        public async Task L_assegnazione_del_supervisore_prevale_sul_blocco_anche_dopo_il_cambio_team()
        {
            await Gestore(_primo);
            var blocco = await Modifica(AzioneGestioneBarca.Blocca, Fascia);
            await Esegui(s => s.Handle(blocco));
            await Esegui(s => s.Handle(new AssegnaTeamCommand
            {
                BarcaId = _barca, TeamId = _primo, Data = Giorno, Slot = Fascia, Oggi = Oggi, Istante = Ora
            }));
            var cambio = await Modifica(AzioneGestioneBarca.CambiaGestore, team: _secondo);
            cambio.Confermato = true;
            await Esegui(s => s.Handle(cambio));
            var cella = (await Scheda()).Giorni[0].Celle[(int)Fascia];
            Assert.True(cella.Bloccata);
            Assert.Equal(OrigineAssegnazione.Supervisore, cella.Origine);
            await Esegui(s => s.Handle(new RimuoviTeamCommand
            {
                BarcaId = _barca, TeamAttualeId = _primo, Data = Giorno, Slot = Fascia, Oggi = Oggi, Istante = Ora
            }));
            cella = (await Scheda()).Giorni[0].Celle[(int)Fascia];
            Assert.True(cella.Bloccata);
            Assert.Equal(StatoSegmento.NonLavorativo, cella.Stato);
        }

        [Fact]
        public async Task Cambio_e_scelta_con_la_stessa_versione_non_possono_riuscire_entrambi()
        {
            await Gestore(_primo);
            var scelta = await Scelta();
            var cambio = await Modifica(AzioneGestioneBarca.CambiaGestore, team: _secondo);
            Assert.True((await Esegui(s => s.Query(Anteprima(cambio)))).Conferma);
            async Task<bool> Esito(Func<Task<EsitoGestioneBarcaDTO>> azione)
            {
                try { await azione(); return true; }
                catch (OperazioneNonConsentitaException) { return false; }
            }
            cambio.Confermato = true;
            var esiti = await Task.WhenAll(Esito(() => Esegui(s => s.Handle(cambio))),
                Esito(() => Esegui(s => s.Handle(scelta))));
            Assert.Single(esiti.Where(x => x));
            var corrente = (await Scheda()).Gestore.Id;
            if (corrente == _primo)
                await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(scelta)));
            else
                Assert.Null(await Esegui(s => s.Query(new GestioneBarcaQuery
                {
                    BarcaId = _barca,
                    Istante = Ora,
                    TeamId = _primo,
                    CapogruppoId = _capo
                })));
        }

        [Fact]
        public async Task Rifiuta_barca_inesistente_team_archiviato_e_modifiche_a_giorni_passati()
        {
            using var db = new PortPlannerDbContext(_db);
            db.Team.Single(t => t.Id == _secondo).DataArchiviazione = Ora;
            db.SaveChanges();
            var cmd = await Modifica(AzioneGestioneBarca.CambiaGestore, team: _secondo);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));
            cmd.BarcaId = Guid.NewGuid();
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));
            await Gestore(_primo);
            var blocco = await Modifica(AzioneGestioneBarca.Blocca);
            blocco.Oggi = Giorno.AddDays(1);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(blocco)));
        }
    }
}
