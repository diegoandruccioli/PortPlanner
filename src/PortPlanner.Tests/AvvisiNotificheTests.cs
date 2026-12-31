using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    public class AvvisiNotificheTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 9, 15, 0, TimeSpan.FromHours(1));

        private static Guid CapogruppoId(PortPlannerDbContext contesto) =>
            contesto.Team.Select(t => t.CapogruppoId.Value).First();

        private static Guid DipendenteId(PortPlannerDbContext contesto) =>
            contesto.Dipendenti.Select(d => d.Id).First();

        private static CreaAvvisoCommand NuovoAvviso(Guid destinatarioId, string link = null, string mittente = null) => new()
        {
            CapogruppoId = destinatarioId,
            Tipo = TipoAvvisoInformativo.TeamInseritoInBarcaGestita,
            Titolo = "Titolo avviso",
            Dettaglio = "Dettaglio avviso",
            Link = link,
            Mittente = mittente,
            Data = Istante
        };

        private static CreaNotificaCommand NuovaNotifica(Guid destinatarioId, string link = null) => new()
        {
            DipendenteId = destinatarioId,
            Tipo = TipoNotifica.NuovoTurno,
            Titolo = "Titolo notifica",
            Dettaglio = "Dettaglio notifica",
            Link = link,
            Data = Istante
        };

        [Fact]
        public async Task Creazione_salva_i_campi_attesi_e_l_istante_passato()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var capogruppoId = CapogruppoId(contesto);
            var dipendenteId = DipendenteId(contesto);

            var avviso = await ServiziDiTest.Avvisi(contesto).Handle(NuovoAvviso(capogruppoId, "/avvisi"));
            var notifica = await ServiziDiTest.Notifiche(contesto).Handle(NuovaNotifica(dipendenteId, "/turni"));

            Assert.Equal(capogruppoId, avviso.CapogruppoId);
            Assert.Equal(TipoAvvisoInformativo.TeamInseritoInBarcaGestita, avviso.Tipo);
            Assert.Equal("Titolo avviso", avviso.Titolo);
            Assert.Equal("Dettaglio avviso", avviso.Dettaglio);
            Assert.Equal("/avvisi", avviso.Link);
            Assert.False(avviso.Letto);
            Assert.Equal(Istante, avviso.Data);
            Assert.Equal(dipendenteId, notifica.DipendenteId);
            Assert.Equal(TipoNotifica.NuovoTurno, notifica.Tipo);
            Assert.Equal("Titolo notifica", notifica.Titolo);
            Assert.Equal("Dettaglio notifica", notifica.Dettaglio);
            Assert.Equal("/turni", notifica.Link);
            Assert.False(notifica.Letto);
            Assert.Equal(Istante, notifica.Data);
        }

        [Fact]
        public async Task Avviso_mittente_opzionale_rispetta_limite_80()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var servizio = ServiziDiTest.Avvisi(contesto);
            var senzaMittente = await servizio.Handle(NuovoAvviso(CapogruppoId(contesto)));
            Assert.Null(senzaMittente.Mittente);

            var mittente = new string('a', 80);
            var comando = NuovoAvviso(CapogruppoId(contesto), mittente: mittente);
            var avviso = await servizio.Handle(comando);
            Assert.Equal(mittente, avviso.Mittente);
            Assert.Equal(mittente, contesto.Avvisi.Single(a => a.Id == avviso.Id).Mittente);

            var mittenteTroppoLungo = NuovoAvviso(CapogruppoId(contesto), mittente: new string('a', 81));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(mittenteTroppoLungo));
        }

        [Fact]
        public async Task I_titoli_vuoti_e_oltre_il_limite_sono_rifiutati()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var avvisi = ServiziDiTest.Avvisi(contesto);
            var notifiche = ServiziDiTest.Notifiche(contesto);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => avvisi.Handle(new CreaAvvisoCommand
            {
                CapogruppoId = CapogruppoId(contesto), Tipo = TipoAvvisoInformativo.SlotSegnatoNonLavorativo,
                Titolo = " ", Data = Istante
            }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => notifiche.Handle(new CreaNotificaCommand
            {
                DipendenteId = DipendenteId(contesto), Tipo = TipoNotifica.NuovoTurno,
                Titolo = new string('a', 121), Data = Istante
            }));
        }

        [Fact]
        public async Task Dettaglio_oltre_il_limite_e_link_assoluti_o_con_doppia_barra_sono_rifiutati()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var avvisi = ServiziDiTest.Avvisi(contesto);
            var notifiche = ServiziDiTest.Notifiche(contesto);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => avvisi.Handle(new CreaAvvisoCommand
            {
                CapogruppoId = CapogruppoId(contesto), Tipo = TipoAvvisoInformativo.SlotSegnatoNonLavorativo,
                Titolo = "Titolo", Dettaglio = new string('a', 501), Data = Istante
            }));
            foreach (var link in new[] { "https://example.invalid", "//example.invalid" })
            {
                await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => avvisi.Handle(NuovoAvviso(CapogruppoId(contesto), link)));
                await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => notifiche.Handle(NuovaNotifica(DipendenteId(contesto), link)));
            }
        }

        [Fact]
        public async Task Link_relativi_e_limiti_massimi_sono_accettati()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var avviso = NuovoAvviso(CapogruppoId(contesto), "/barca/1");
            avviso.Titolo = new string('a', 120);
            avviso.Dettaglio = new string('b', 500);
            var notifica = NuovaNotifica(DipendenteId(contesto), "/turni");

            Assert.Equal("/barca/1", (await ServiziDiTest.Avvisi(contesto).Handle(avviso)).Link);
            Assert.Equal("/turni", (await ServiziDiTest.Notifiche(contesto).Handle(notifica)).Link);
        }

        [Fact]
        public async Task Enum_non_definiti_sono_rifiutati()
        {
            using var contesto = ContestoDiTest.ConSeed();

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Avvisi(contesto).Handle(new CreaAvvisoCommand
            {
                CapogruppoId = CapogruppoId(contesto), Tipo = (TipoAvvisoInformativo)999,
                Titolo = "Titolo", Data = Istante
            }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Notifiche(contesto).Handle(new CreaNotificaCommand
            {
                DipendenteId = DipendenteId(contesto), Tipo = (TipoNotifica)999,
                Titolo = "Titolo", Data = Istante
            }));
        }

        [Fact]
        public async Task Un_destinatario_diverso_non_vede_il_messaggio()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var capogruppoId = CapogruppoId(contesto);
            var destinatarioNotifica = DipendenteId(contesto);
            var altroDipendenteId = contesto.Dipendenti.Select(d => d.Id)
                .First(id => id != capogruppoId && id != destinatarioNotifica
                    && contesto.Notifiche.Any(n => n.DipendenteId == id) == false);
            var servizioAvvisi = ServiziDiTest.Avvisi(contesto);
            var servizioNotifiche = ServiziDiTest.Notifiche(contesto);

            var avviso = await servizioAvvisi.Handle(NuovoAvviso(capogruppoId));
            var notifica = await servizioNotifiche.Handle(NuovaNotifica(destinatarioNotifica));

            Assert.Empty(await servizioAvvisi.Query(new AvvisiQuery { CapogruppoId = altroDipendenteId }));
            Assert.Empty(await servizioNotifiche.Query(new NotificheQuery { DipendenteId = altroDipendenteId }));
            Assert.Equal(0, await servizioAvvisi.Query(new ContaAvvisiNonLettiQuery { CapogruppoId = altroDipendenteId }));
            Assert.Equal(0, await servizioNotifiche.Query(new ContaNotificheNonLetteQuery { DipendenteId = altroDipendenteId }));
            Assert.NotEqual(altroDipendenteId, avviso.CapogruppoId);
            Assert.NotEqual(altroDipendenteId, notifica.DipendenteId);
        }

        [Fact]
        public async Task Lista_vuota_e_contatore_zero_per_destinatari_senza_messaggi()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var destinatarioInesistente = Guid.NewGuid();
            var avvisi = ServiziDiTest.Avvisi(contesto);
            var notifiche = ServiziDiTest.Notifiche(contesto);

            Assert.Empty(await avvisi.Query(new AvvisiQuery { CapogruppoId = destinatarioInesistente }));
            Assert.Empty(await notifiche.Query(new NotificheQuery { DipendenteId = destinatarioInesistente }));
            Assert.Equal(0, await avvisi.Query(new ContaAvvisiNonLettiQuery { CapogruppoId = destinatarioInesistente }));
            Assert.Equal(0, await notifiche.Query(new ContaNotificheNonLetteQuery { DipendenteId = destinatarioInesistente }));
        }

        [Fact]
        public async Task Segna_singolo_e_tutti_come_letti_e_idempotente_senza_cambiare_la_data()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var capogruppoId = CapogruppoId(contesto);
            var dipendenteId = DipendenteId(contesto);
            var servizioAvvisi = ServiziDiTest.Avvisi(contesto);
            var servizioNotifiche = ServiziDiTest.Notifiche(contesto);
            var avviso = await servizioAvvisi.Handle(NuovoAvviso(capogruppoId));
            var notifica = await servizioNotifiche.Handle(NuovaNotifica(dipendenteId));

            await servizioAvvisi.Handle(new SegnaAvvisoLettoCommand
            {
                AvvisoId = avviso.Id,
                CapogruppoId = capogruppoId
            });
            await servizioAvvisi.Handle(new SegnaAvvisoLettoCommand
            {
                AvvisoId = avviso.Id,
                CapogruppoId = capogruppoId
            });
            await servizioNotifiche.Handle(new SegnaNotificaLettaCommand
            {
                NotificaId = notifica.Id,
                DipendenteId = dipendenteId
            });
            await servizioNotifiche.Handle(new SegnaNotificaLettaCommand
            {
                NotificaId = notifica.Id,
                DipendenteId = dipendenteId
            });
            await servizioAvvisi.Handle(new SegnaTuttiAvvisiLettiCommand { CapogruppoId = capogruppoId });
            await servizioNotifiche.Handle(new SegnaTutteNotificheLetteCommand { DipendenteId = dipendenteId });

            Assert.Equal(0, await servizioAvvisi.Query(new ContaAvvisiNonLettiQuery { CapogruppoId = capogruppoId }));
            Assert.Equal(0, await servizioNotifiche.Query(new ContaNotificheNonLetteQuery { DipendenteId = dipendenteId }));
            Assert.Equal(Istante, (await servizioAvvisi.Query(new AvvisiQuery { CapogruppoId = capogruppoId }))
                .Single(a => a.Id == avviso.Id).Data);
            Assert.Equal(Istante, (await servizioNotifiche.Query(new NotificheQuery { DipendenteId = dipendenteId }))
                .Single(n => n.Id == notifica.Id).Data);
        }

        [Fact]
        public async Task Un_altro_destinatario_non_puo_segnare_come_letti_avviso_e_notifica()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var capogruppoId = CapogruppoId(contesto);
            var altroCapogruppoId = contesto.Team.Select(t => t.CapogruppoId).First(id => id != capogruppoId);
            var dipendenteId = DipendenteId(contesto);
            var altroDipendenteId = contesto.Dipendenti.Select(d => d.Id).First(id => id != dipendenteId);
            var servizioAvvisi = ServiziDiTest.Avvisi(contesto);
            var servizioNotifiche = ServiziDiTest.Notifiche(contesto);
            var avviso = await servizioAvvisi.Handle(NuovoAvviso(capogruppoId));
            var notifica = await servizioNotifiche.Handle(NuovaNotifica(dipendenteId));

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizioAvvisi.Handle(new SegnaAvvisoLettoCommand
                {
                    AvvisoId = avviso.Id,
                    CapogruppoId = altroCapogruppoId.Value
                }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizioNotifiche.Handle(new SegnaNotificaLettaCommand
                {
                    NotificaId = notifica.Id,
                    DipendenteId = altroDipendenteId
                }));

            Assert.False(contesto.Avvisi.Single(a => a.Id == avviso.Id).Letto);
            Assert.False(contesto.Notifiche.Single(n => n.Id == notifica.Id).Letto);
        }

        [Fact]
        public async Task Il_filtro_solo_non_letti_separa_avvisi_e_notifiche_letti()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var capogruppoId = contesto.Team.Select(t => t.CapogruppoId)
                .First(id => contesto.Avvisi.Any(a => a.CapogruppoId == id) == false);
            var dipendenteId = contesto.Dipendenti.Select(d => d.Id)
                .First(id => contesto.Notifiche.Any(n => n.DipendenteId == id) == false);
            var servizioAvvisi = ServiziDiTest.Avvisi(contesto);
            var servizioNotifiche = ServiziDiTest.Notifiche(contesto);
            var avvisoLetto = await servizioAvvisi.Handle(NuovoAvviso(capogruppoId.Value));
            var avvisoNonLetto = await servizioAvvisi.Handle(NuovoAvviso(capogruppoId.Value));
            var notificaLetta = await servizioNotifiche.Handle(NuovaNotifica(dipendenteId));
            var notificaNonLetta = await servizioNotifiche.Handle(NuovaNotifica(dipendenteId));
            await servizioAvvisi.Handle(new SegnaAvvisoLettoCommand
            {
                AvvisoId = avvisoLetto.Id,
                CapogruppoId = capogruppoId.Value
            });
            await servizioNotifiche.Handle(new SegnaNotificaLettaCommand
            {
                NotificaId = notificaLetta.Id,
                DipendenteId = dipendenteId
            });

            var avvisiNonLetti = await servizioAvvisi.Query(new AvvisiQuery { CapogruppoId = capogruppoId.Value, SoloNonLetti = true });
            var avvisiTutti = await servizioAvvisi.Query(new AvvisiQuery { CapogruppoId = capogruppoId.Value, SoloNonLetti = false });
            var avvisiDefault = await servizioAvvisi.Query(new AvvisiQuery { CapogruppoId = capogruppoId.Value });
            var notificheNonLette = await servizioNotifiche.Query(new NotificheQuery { DipendenteId = dipendenteId, SoloNonLetti = true });
            var notificheTutte = await servizioNotifiche.Query(new NotificheQuery { DipendenteId = dipendenteId, SoloNonLetti = false });
            var notificheDefault = await servizioNotifiche.Query(new NotificheQuery { DipendenteId = dipendenteId });

            Assert.Equal(avvisoNonLetto.Id, Assert.Single(avvisiNonLetti).Id);
            Assert.Equal(2, avvisiTutti.Count);
            Assert.Equal(2, avvisiDefault.Count);
            Assert.Equal(notificaNonLetta.Id, Assert.Single(notificheNonLette).Id);
            Assert.Equal(2, notificheTutte.Count);
            Assert.Equal(2, notificheDefault.Count);
        }

        [Fact]
        public async Task Notifica_rifiuta_dettaglio_di_501_caratteri_e_accetta_500()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var comando = NuovaNotifica(DipendenteId(contesto));
            comando.Dettaglio = new string('d', 501);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Notifiche(contesto).Handle(comando));

            comando.Dettaglio = new string('d', 500);
            var notifica = await ServiziDiTest.Notifiche(contesto).Handle(comando);
            Assert.Equal(500, notifica.Dettaglio.Length);
        }

        [Fact]
        public void Seed_contiene_date_relative_a_oggi_per_avvisi_e_notifiche()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var ieri = new DateTimeOffset(Oggi.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var dueGiorniFa = new DateTimeOffset(Oggi.AddDays(-2).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

            Assert.Equal(2, contesto.Avvisi.Count());
            Assert.Equal(2, contesto.Notifiche.Count());
            Assert.Contains(contesto.Avvisi, a => a.Data == ieri);
            Assert.Contains(contesto.Avvisi, a => a.Data == dueGiorniFa);
            Assert.Contains(contesto.Notifiche, n => n.Data == ieri);
            Assert.Contains(contesto.Notifiche, n => n.Data == dueGiorniFa);
        }

        // Gli avvisi che non riguardano i vincoli contrattuali di chi entra nello slot.
        private static IQueryable<Avviso> SenzaVincoli(PortPlannerDbContext contesto) =>
            contesto.Avvisi.Where(a => a.Tipo != TipoAvvisoInformativo.VincoloContrattualeViolato);

        [Fact]
        public async Task Assegnare_un_team_a_una_barca_gestita_crea_avviso_con_istante_del_comando()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var barca = contesto.Barche.Include(b => b.Gestione).ThenInclude(g => g.TeamGestore)
                .First(b => b.Gestione.TeamGestoreId != null);
            var (data, slot) = SlotLibero(contesto, barca.Id, barca.Arrivo < Oggi ? Oggi : barca.Arrivo, barca.Partenza);
            var teamId = contesto.Team.Select(t => t.Id).First(id => id != barca.Gestione.TeamGestoreId);
            var prima = SenzaVincoli(contesto).Count();
            var servizio = ServiziDiTest.Pianificazione(contesto);

            await servizio.Handle(new AssegnaTeamCommand
            {
                BarcaId = barca.Id, Data = data, Slot = slot, TeamId = teamId,
                Oggi = Oggi, Istante = Istante
            });

            var avviso = SenzaVincoli(contesto).OrderByDescending(a => a.Data).First();
            Assert.Equal(prima + 1, SenzaVincoli(contesto).Count());
            Assert.Equal(barca.Gestione.TeamGestore.CapogruppoId, avviso.CapogruppoId);
            Assert.Equal(TipoAvvisoInformativo.TeamInseritoInBarcaGestita, avviso.Tipo);
            Assert.Equal(Istante, avviso.Data);
        }

        [Fact]
        public async Task Avviso_team_inserito_usa_orari()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var barca = contesto.Barche.Include(b => b.Gestione).ThenInclude(g => g.TeamGestore)
                .First(b => b.Gestione.TeamGestoreId != null);
            var (data, slot) = SlotLibero(contesto, barca.Id, barca.Arrivo < Oggi ? Oggi : barca.Arrivo, barca.Partenza);
            var teamId = contesto.Team.Select(t => t.Id).First(id => id != barca.Gestione.TeamGestoreId);

            await ServiziDiTest.Pianificazione(contesto).Handle(new AssegnaTeamCommand
            {
                BarcaId = barca.Id, Data = data, Slot = slot, TeamId = teamId, Oggi = Oggi, Istante = Istante
            });

            var avviso = SenzaVincoli(contesto).OrderByDescending(a => a.Data).First();
            Assert.Contains($"slot {slot.OraInizio():00}:00–{slot.OraFine():00}:00 del {data:dd/MM/yyyy}", avviso.Dettaglio);
            Assert.DoesNotContain(slot.ToString(), avviso.Dettaglio);
        }

        [Fact]
        public async Task Assegnare_il_team_gestore_alla_propria_barca_non_crea_avvisi()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var barca = contesto.Barche.Include(b => b.Gestione).First(b => b.Gestione.TeamGestoreId != null);
            var (data, slot) = SlotLibero(contesto, barca.Id, barca.Arrivo < Oggi ? Oggi : barca.Arrivo, barca.Partenza);
            var prima = SenzaVincoli(contesto).Count();

            await ServiziDiTest.Pianificazione(contesto).Handle(new AssegnaTeamCommand
            {
                BarcaId = barca.Id, Data = data, Slot = slot, TeamId = barca.Gestione.TeamGestoreId.Value,
                Oggi = Oggi, Istante = Istante
            });

            Assert.Equal(prima, SenzaVincoli(contesto).Count());
        }

        [Fact]
        public async Task Bloccare_uno_slot_di_una_barca_gestita_crea_avviso()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var barca = contesto.Barche.Include(b => b.Gestione).ThenInclude(g => g.TeamGestore)
                .First(b => b.Gestione.TeamGestoreId != null);
            var (data, slot) = SlotLibero(contesto, barca.Id, barca.Arrivo < Oggi ? Oggi : barca.Arrivo, barca.Partenza);
            var prima = contesto.Avvisi.Count();

            await ServiziDiTest.Pianificazione(contesto).Handle(new BloccaSlotCommand
            {
                BarcaId = barca.Id, Data = data, Slot = slot, Oggi = Oggi, Istante = Istante
            });

            var avviso = contesto.Avvisi.OrderByDescending(a => a.Data).First();
            Assert.Equal(prima + 1, contesto.Avvisi.Count());
            Assert.Equal(barca.Gestione.TeamGestore.CapogruppoId, avviso.CapogruppoId);
            Assert.Equal(TipoAvvisoInformativo.SlotSegnatoNonLavorativo, avviso.Tipo);
            Assert.Equal(Istante, avviso.Data);
        }

        [Fact]
        public async Task Avviso_slot_non_lavorativo_usa_orari()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var barca = contesto.Barche.Include(b => b.Gestione).ThenInclude(g => g.TeamGestore)
                .First(b => b.Gestione.TeamGestoreId != null);
            var (data, slot) = SlotLibero(contesto, barca.Id, barca.Arrivo < Oggi ? Oggi : barca.Arrivo, barca.Partenza);

            await ServiziDiTest.Pianificazione(contesto).Handle(new BloccaSlotCommand
            {
                BarcaId = barca.Id, Data = data, Slot = slot, Oggi = Oggi, Istante = Istante
            });

            var avviso = contesto.Avvisi.OrderByDescending(a => a.Data).First();
            Assert.Contains($"slot {slot.OraInizio():00}:00–{slot.OraFine():00}:00 del {data:dd/MM/yyyy}", avviso.Dettaglio);
            Assert.DoesNotContain(slot.ToString(), avviso.Dettaglio);
        }

        [Fact]
        public async Task Riassegnare_lo_stesso_team_non_crea_un_altro_avviso()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var barca = contesto.Barche.Include(b => b.Gestione).First(b => b.Gestione.TeamGestoreId != null);
            var (data, slot) = SlotLibero(contesto, barca.Id, barca.Arrivo < Oggi ? Oggi : barca.Arrivo, barca.Partenza);
            var teamId = contesto.Team.Select(t => t.Id).First(id => id != barca.Gestione.TeamGestoreId);
            var servizio = ServiziDiTest.Pianificazione(contesto);
            await servizio.Handle(new AssegnaTeamCommand
            {
                BarcaId = barca.Id, Data = data, Slot = slot, TeamId = teamId, Oggi = Oggi, Istante = Istante
            });
            var prima = contesto.Avvisi.Count();

            await ServizioAssegnaStesso(servizio, barca.Id, data, slot, teamId);

            Assert.Equal(prima, contesto.Avvisi.Count());
        }

        [Fact]
        public async Task Ribloccare_uno_slot_gia_bloccato_non_crea_un_altro_avviso()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var barca = contesto.Barche.Include(b => b.Gestione).First(b => b.Gestione.TeamGestoreId != null);
            var (data, slot) = SlotLibero(contesto, barca.Id, barca.Arrivo < Oggi ? Oggi : barca.Arrivo, barca.Partenza);
            var servizio = ServiziDiTest.Pianificazione(contesto);
            var cmd = new BloccaSlotCommand { BarcaId = barca.Id, Data = data, Slot = slot, Oggi = Oggi, Istante = Istante };
            await servizio.Handle(cmd);
            var prima = contesto.Avvisi.Count();

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(cmd));

            Assert.Equal(prima, contesto.Avvisi.Count());
        }

        [Fact]
        public async Task Barca_non_gestita_non_genera_avvisi()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var barca = contesto.Barche.Include(b => b.Gestione).First(b => b.Gestione.TeamGestoreId == null);
            var inizio = barca.Arrivo < Oggi ? Oggi : barca.Arrivo;
            var (dataAssegnazione, slotAssegnazione) = SlotLibero(contesto, barca.Id, inizio, barca.Partenza);
            var teamId = contesto.Team.Select(t => t.Id).First();
            var servizio = ServiziDiTest.Pianificazione(contesto);
            var prima = contesto.Avvisi.Count();

            await servizio.Handle(new AssegnaTeamCommand
            {
                BarcaId = barca.Id, Data = dataAssegnazione, Slot = slotAssegnazione, TeamId = teamId,
                Oggi = Oggi, Istante = Istante
            });
            var (dataBlocco, slotBlocco) = SlotLibero(contesto, barca.Id, inizio, barca.Partenza);
            await servizio.Handle(new BloccaSlotCommand
            {
                BarcaId = barca.Id, Data = dataBlocco, Slot = slotBlocco, Oggi = Oggi, Istante = Istante
            });

            Assert.Equal(prima, contesto.Avvisi.Count());
        }

        private static async Task ServizioAssegnaStesso(PianificazioneService servizio, Guid barcaId, DateOnly data, Slot slot, Guid teamId)
        {
            var comando = new AssegnaTeamCommand
            {
                BarcaId = barcaId, Data = data, Slot = slot, TeamId = teamId, TeamAttualeId = teamId,
                Oggi = Oggi, Istante = Istante
            };
            try
            {
                await servizio.Handle(comando);
            }
            catch (OperazioneNonConsentitaException)
            {
            }
        }

        private static (DateOnly Data, Slot Slot) SlotLibero(PortPlannerDbContext contesto, Guid barcaId, DateOnly dal, DateOnly al)
        {
            for (var data = dal; data <= al; data = data.AddDays(1))
            {
                foreach (var slot in Enum.GetValues<Slot>())
                {
                    var occupato = contesto.AssegnazioniTeam.Any(a => a.BarcaId == barcaId && a.Data == data && a.Slot == slot);
                    var bloccato = contesto.SlotNonLavorativi.Any(s => s.BarcaId == barcaId && s.Data == data && s.Slot == slot);
                    if (occupato == false && bloccato == false)
                        return (data, slot);
                }
            }

            throw new InvalidOperationException("Non è stato trovato uno slot libero per il test.");
        }

        [Fact]
        public async Task TipoNotifica_include_permesso_approvato_e_ferie_rifiutate()
        {
            Assert.True(Enum.TryParse("PermessoApprovato", out TipoNotifica permessoApprovato),
                "TipoNotifica.PermessoApprovato non è ancora definito.");
            Assert.True(Enum.TryParse("FerieRifiutate", out TipoNotifica ferieRifiutate),
                "TipoNotifica.FerieRifiutate non è ancora definito.");

            using var contesto = ContestoDiTest.ConSeed();
            var dipendenteId = DipendenteId(contesto);
            var servizio = ServiziDiTest.Notifiche(contesto);

            var permesso = await servizio.Handle(new CreaNotificaCommand
            {
                DipendenteId = dipendenteId,
                Tipo = permessoApprovato,
                Titolo = "Permesso approvato",
                Data = Istante
            });
            var ferie = await servizio.Handle(new CreaNotificaCommand
            {
                DipendenteId = dipendenteId,
                Tipo = ferieRifiutate,
                Titolo = "Ferie rifiutate",
                Data = Istante
            });

            Assert.Equal(permessoApprovato, permesso.Tipo);
            Assert.Equal(ferieRifiutate, ferie.Tipo);
        }

        [Fact]
        public async Task ApprovaAssenza_crea_FerieApprovate_o_PermessoApprovato()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = contesto.Dipendenti.Include(d => d.Utente).First();
            var supervisoreId = contesto.Utenti.Single(u => u.IsSupervisore).Id;
            var assenze = ServiziDiTest.Assenze(contesto);
            var notifiche = ServiziDiTest.Notifiche(contesto);

            var ferie = await assenze.Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendente.Id,
                Tipo = TipoAssenza.Ferie,
                Dal = Oggi.AddDays(10),
                Al = Oggi.AddDays(12),
                RichiedenteId = dipendente.UtenteId,
                Istante = Istante
            });
            var permesso = await assenze.Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendente.Id,
                Tipo = TipoAssenza.Permesso,
                Dal = Oggi.AddDays(15),
                Al = Oggi.AddDays(15),
                RichiedenteId = dipendente.UtenteId,
                Istante = Istante
            });

            await assenze.Handle(new ApprovaAssenzaCommand
            {
                AssenzaId = ferie.Id,
                DecisoreId = supervisoreId,
                Istante = Istante
            });
            await assenze.Handle(new ApprovaAssenzaCommand
            {
                AssenzaId = permesso.Id,
                DecisoreId = supervisoreId,
                Istante = Istante
            });

            var elenco = await notifiche.Query(new NotificheQuery { DipendenteId = dipendente.Id });
            Assert.Contains(elenco, n => n.Tipo == TipoNotifica.FerieApprovate && n.Link == "/Dipendente/Turni" && n.Data == Istante);
            Assert.True(Enum.TryParse("PermessoApprovato", out TipoNotifica permessoApprovato),
                "TipoNotifica.PermessoApprovato non è ancora definito.");
            Assert.Contains(elenco, n => n.Tipo == permessoApprovato && n.Link == "/Dipendente/Turni" && n.Data == Istante);
        }

        [Fact]
        public async Task RifiutaAssenza_crea_FerieRifiutate_o_PermessoRifiutato_con_motivo()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = contesto.Dipendenti.Include(d => d.Utente).First();
            var supervisoreId = contesto.Utenti.Single(u => u.IsSupervisore).Id;
            var assenze = ServiziDiTest.Assenze(contesto);
            var notifiche = ServiziDiTest.Notifiche(contesto);

            var ferie = await assenze.Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendente.Id,
                Tipo = TipoAssenza.Ferie,
                Dal = Oggi.AddDays(10),
                Al = Oggi.AddDays(11),
                RichiedenteId = dipendente.UtenteId,
                Istante = Istante
            });
            var permesso = await assenze.Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendente.Id,
                Tipo = TipoAssenza.Permesso,
                Dal = Oggi.AddDays(16),
                Al = Oggi.AddDays(16),
                RichiedenteId = dipendente.UtenteId,
                Istante = Istante
            });

            await assenze.Handle(new RifiutaAssenzaCommand
            {
                AssenzaId = ferie.Id,
                DecisoreId = supervisoreId,
                Istante = Istante
            });
            await assenze.Handle(new RifiutaAssenzaCommand
            {
                AssenzaId = permesso.Id,
                DecisoreId = supervisoreId,
                MotivoRifiuto = "Copertura turno insufficiente",
                Istante = Istante
            });

            var elenco = await notifiche.Query(new NotificheQuery { DipendenteId = dipendente.Id });
            Assert.True(Enum.TryParse("FerieRifiutate", out TipoNotifica ferieRifiutate),
                "TipoNotifica.FerieRifiutate non è ancora definito.");
            Assert.Contains(elenco, n => n.Tipo == ferieRifiutate && n.Link == "/Dipendente/Turni" && n.Data == Istante);
            Assert.Contains(elenco, n => n.Tipo == TipoNotifica.PermessoRifiutato
                && n.Link == "/Dipendente/Turni"
                && n.Dettaglio.Contains("Copertura turno insufficiente", StringComparison.Ordinal)
                && n.Data == Istante);
        }

        [Fact]
        public async Task RegistraMalattia_crea_MalattiaRegistrata()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendenteId = DipendenteId(contesto);
            var supervisoreId = contesto.Utenti.Single(u => u.IsSupervisore).Id;
            var assenze = ServiziDiTest.Assenze(contesto);
            var notifiche = ServiziDiTest.Notifiche(contesto);

            await assenze.Handle(new RegistraMalattiaCommand
            {
                DipendenteId = dipendenteId,
                Dal = Oggi.AddDays(2),
                Al = Oggi.AddDays(4),
                DecisoreId = supervisoreId,
                Istante = Istante
            });

            var elenco = await notifiche.Query(new NotificheQuery { DipendenteId = dipendenteId });
            Assert.Contains(elenco, n => n.Tipo == TipoNotifica.MalattiaRegistrata && n.Link == "/Dipendente/Turni" && n.Data == Istante);
        }
    }
}
