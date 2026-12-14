using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Notifiche;
using PortPlanner.Web;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR;
using PortPlanner.Web.SignalR.Hubs.Events;

namespace PortPlanner.Tests
{
    public sealed class SignalRTests : IDisposable
    {
        private readonly WebApplicationFactory<Program> _factory = new();
        private static int _giorniRichiesta;

        public void Dispose() => _factory.Dispose();

        private WebApplicationFactory<Program> App(RecordingPublisher publisher = null,
            Action<IServiceCollection> altriServizi = null)
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(options);
                if (publisher != null)
                    services.AddSingleton<IPublishDomainEvents>(publisher);
                altriServizi?.Invoke(services);
            }));
        }

        [Fact]
        public void GruppiHub_assegna_solo_il_gruppo_del_profilo_autorizzato()
        {
            var dipendenteId = Guid.NewGuid();

            Assert.Equal(new[] { GruppiHub.Supervisori }, GruppiHub.Per(Principale(Profili.Supervisore)));
            Assert.Equal(new[] { GruppiHub.Capogruppi }, GruppiHub.Per(Principale(Profili.Capogruppo)));
            Assert.Equal(new[] { GruppiHub.Dipendente(dipendenteId) },
                GruppiHub.Per(Principale(Profili.Dipendente, dipendenteId.ToString())));
            Assert.Empty(GruppiHub.Per(Principale(Profili.Dipendente)));
            Assert.Empty(GruppiHub.Per(null));
        }

        [Fact]
        public async Task I_layout_espongono_badge_e_script_realtime_per_i_profili_corretti()
        {
            using var app = App();
            using var capogruppo = await Collegato(app, "anna.conti@portplanner.it");
            using var dipendente = await Collegato(app, "sara.fontana@portplanner.it");
            using var supervisore = await Collegato(app, "mario.rossi@portplanner.it");
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                foreach (var avviso in await db.Avvisi.ToListAsync())
                    avviso.Letto = true;
                foreach (var notifica in await db.Notifiche.ToListAsync())
                    notifica.Letto = true;
                await db.SaveChangesAsync();
            }

            var homeCapo = await capogruppo.GetStringAsync("/Capogruppo/Home");
            Assert.Matches("id=\"badgeAvvisi\"[^>]*class=\"[^\"]*d-none", homeCapo);
            Assert.Contains("/js/bundle-signalr.js", homeCapo);
            Assert.Contains("/js/componenti/pp-tempo-reale.js", homeCapo);
            Assert.True(homeCapo.IndexOf("pp-tempo-reale.js", StringComparison.Ordinal)
                < homeCapo.IndexOf("/Areas/Capogruppo/Home/Index.js", StringComparison.Ordinal));

            var piano = await capogruppo.GetStringAsync("/Capogruppo/Pianificazione");
            Assert.Contains("PortPlanner.ricaricaQuandoLibera()", piano);
            Assert.True(piano.IndexOf("pp-tempo-reale.js", StringComparison.Ordinal)
                < piano.IndexOf("PortPlanner.ricaricaQuandoLibera()", StringComparison.Ordinal));

            var homeSupervisore = await supervisore.GetStringAsync("/Supervisore/Home");
            Assert.DoesNotContain("id=\"badgeAvvisi\"", homeSupervisore);
            Assert.Contains("/js/bundle-signalr.js", homeSupervisore);
            Assert.Contains("/js/componenti/pp-tempo-reale.js", homeSupervisore);
            Assert.Contains("HomeAggiornata: modello.ricarica", homeSupervisore);

            var turni = await dipendente.GetStringAsync("/Dipendente/Turni");
            Assert.Contains("id=\"campanella\"", turni);
            Assert.Matches("id=\"badgeNotifiche\"[^>]*class=\"[^\"]*d-none", turni);
            Assert.Contains("/js/bundle-signalr.js", turni);
            Assert.Contains("/js/componenti/pp-tempo-reale.js", turni);
            var notifiche = await dipendente.GetStringAsync("/Dipendente/Notifiche");
            Assert.DoesNotContain("id=\"campanella\"", notifiche);
            Assert.Contains("/js/bundle-signalr.js", notifiche);
            Assert.Contains("/js/componenti/pp-tempo-reale.js", notifiche);
            Assert.Contains("NotificheCambiate: async", notifiche);
        }

        [Fact]
        public async Task Esegui_pubblica_dopo_il_successo_non_pubblica_su_400_e_non_fa_fallire_il_comando()
        {
            var publisher = new RecordingPublisher();
            using var app = App(publisher);
            using var client = await Collegato(app, "mario.rossi@portplanner.it");
            var tokenPage = await client.GetStringAsync("/Supervisore/Assenze");
            var slot = await TrovaSlotLibero(app);

            var riuscita = await PostJson(client, tokenPage, "/Supervisore/DettaglioGiorno/Blocca", new
            {
                barcaId = slot.BarcaId,
                data = slot.Data.ToString("yyyy-MM-dd"),
                slot = (int)slot.Slot
            });

            Assert.Equal(HttpStatusCode.OK, riuscita.StatusCode);
            Assert.Contains(publisher.Eventi, evento => evento is HomeAggiornataEvent);
            Assert.Contains(publisher.Eventi, evento => evento is AvvisiCambiatiEvent);
            publisher.Pulisci();

            var nonRiuscita = await PostJson(client, tokenPage, "/Supervisore/DettaglioGiorno/Blocca", new
            {
                barcaId = slot.BarcaId,
                data = slot.Data.ToString("yyyy-MM-dd"),
                slot = (int)slot.Slot
            });

            Assert.Equal(HttpStatusCode.BadRequest, nonRiuscita.StatusCode);
            Assert.Empty(publisher.Eventi);

            publisher.Lancia = true;
            var altroSlot = await TrovaSlotLibero(app);
            var publisherNonDisponibile = await PostJson(client, tokenPage, "/Supervisore/DettaglioGiorno/Blocca", new
            {
                barcaId = altroSlot.BarcaId,
                data = altroSlot.Data.ToString("yyyy-MM-dd"),
                slot = (int)altroSlot.Slot
            });

            Assert.Equal(HttpStatusCode.OK, publisherNonDisponibile.StatusCode);
        }

        [Fact]
        public async Task Pubblicando_notifiche_turno_tolto_invia_evento()
        {
            var publisher = new RecordingPublisher();
            using var app = App(publisher);
            using var client = await Collegato(app, "mario.rossi@portplanner.it");
            var tokenPage = await client.GetStringAsync("/Supervisore/Assenze");
            var dipendenteId = await DipendenteSaraId(app);
            Guid barcaId;
            Guid teamId;
            Slot slot;
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var assegnazione = await db.AssegnazioniPersone
                    .Where(p => p.DipendenteId == dipendenteId && p.AssegnazioneTeam.Data == Orologio.Oggi)
                    .Select(p => new
                    {
                        p.AssegnazioneTeam.BarcaId,
                        p.AssegnazioneTeam.TeamId,
                        p.AssegnazioneTeam.Slot
                    })
                    .FirstAsync();
                barcaId = assegnazione.BarcaId;
                teamId = assegnazione.TeamId;
                slot = assegnazione.Slot;
            }

            using var risposta = await PostJson(client, tokenPage, "/Supervisore/GestioneSlot/Rimuovi", new
            {
                barcaId,
                data = Orologio.Oggi.ToString("yyyy-MM-dd"),
                slot = (int)slot,
                teamAttualeId = teamId,
                dipendenteId
            });

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            NotificheCambiateEvent eventoNotifiche = Assert.IsType<NotificheCambiateEvent>(
                Assert.Single(publisher.Eventi.OfType<NotificheCambiateEvent>()));
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var id = await db.Notifiche
                    .Where(n => n.DipendenteId == dipendenteId && n.Tipo == TipoNotifica.TurnoRimosso)
                    .Select(n => n.Id)
                    .SingleAsync();
                var nonLette = await db.Notifiche.CountAsync(n => n.DipendenteId == dipendenteId && !n.Letto);
                Assert.Contains(id, eventoNotifiche.NotificaIds);
                Assert.Equal(nonLette, eventoNotifiche.NonLette);
            }
        }

        // Il comando è già salvato: se il conteggio delle notifiche non si può ottenere, la risposta resta 200.
        [Fact]
        public async Task Errore_nel_conteggio_notifiche_non_fa_fallire_il_comando_del_supervisore()
        {
            var publisher = new RecordingPublisher();
            using var app = App(publisher, servizi => servizi.AddScoped<NotificheService>(
                _ => throw new InvalidOperationException("Conteggio non disponibile.")));
            using var client = await Collegato(app, "mario.rossi@portplanner.it");
            var tokenPage = await client.GetStringAsync("/Supervisore/Assenze");
            var (dipendenteId, barcaId, teamId, slot) = await TurnoDiSaraOggi(app);

            using var risposta = await PostJson(client, tokenPage, "/Supervisore/GestioneSlot/Rimuovi", new
            {
                barcaId,
                data = Orologio.Oggi.ToString("yyyy-MM-dd"),
                slot = (int)slot,
                teamAttualeId = teamId,
                dipendenteId
            });

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            Assert.False(await db.AssegnazioniPersone.AnyAsync(p => p.DipendenteId == dipendenteId
                && p.AssegnazioneTeam.Data == Orologio.Oggi && p.AssegnazioneTeam.Slot == slot));
            Assert.Single(await db.Notifiche
                .Where(n => n.DipendenteId == dipendenteId && n.Tipo == TipoNotifica.TurnoRimosso).ToListAsync());
            Assert.Empty(publisher.Eventi.OfType<NotificheCambiateEvent>());
        }

        // Il gettone di annullamento del capogruppo si registra anche se il tempo reale non risponde.
        [Fact]
        public async Task Errore_nel_conteggio_notifiche_non_toglie_il_gettone_di_annullamento_al_capogruppo()
        {
            using var app = App(new RecordingPublisher(), servizi => servizi.AddScoped<NotificheService>(
                _ => throw new InvalidOperationException("Conteggio non disponibile.")));
            using var client = await Collegato(app, "anna.conti@portplanner.it");
            var tokenPage = await client.GetStringAsync("/Capogruppo/Home");
            var (dipendenteId, barcaId, _, slot) = await TurnoDiSaraOggi(app);

            using var risposta = await PostJson(client, tokenPage, "/Capogruppo/GestioneSlot/Rimuovi", new
            {
                barcaId,
                data = Orologio.Oggi.ToString("yyyy-MM-dd"),
                slot = (int)slot,
                dipendenteId
            });

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var json = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("gettone").GetString()));
        }

        [Fact]
        public async Task Publisher_rifiuta_eventi_sconosciuti()
        {
            var publisher = new SignalrPublishDomainEvents(null);

            var errore = await Assert.ThrowsAsync<ArgumentException>(() => publisher.Publish(new object()));

            Assert.StartsWith("Evento sconosciuto:", errore.Message);
        }

        [Fact]
        public async Task Conteggio_notifiche_e_avvisi_usa_il_destinatario_collegato_e_rifiuta_gli_altri_profili()
        {
            using var app = App();
            using var dipendente = await Collegato(app, "sara.fontana@portplanner.it");
            using var capogruppo = await Collegato(app, "anna.conti@portplanner.it");
            using var supervisore = await Collegato(app, "mario.rossi@portplanner.it");

            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var sara = await db.Dipendenti.SingleAsync(d => d.Utente.Email == "sara.fontana@portplanner.it");
                var anna = await db.Dipendenti.SingleAsync(d => d.Utente.Email == "anna.conti@portplanner.it");
                var notifiche = new NotificheService(db);
                var prima = await notifiche.ContaNonLetti(sara.Id);
                db.Notifiche.Add(new Notifica
                {
                    DipendenteId = sara.Id,
                    Tipo = TipoNotifica.NuovoTurno,
                    Titolo = "Conteggio personale",
                    Data = DateTimeOffset.UtcNow
                });
                db.Notifiche.Add(new Notifica
                {
                    DipendenteId = anna.Id,
                    Tipo = TipoNotifica.NuovoTurno,
                    Titolo = "Notifica di un altro destinatario",
                    Data = DateTimeOffset.UtcNow
                });
                await db.SaveChangesAsync();

                using var rispostaNotifiche = await dipendente.GetAsync("/Dipendente/Notifiche/Conteggio");
                Assert.Equal(HttpStatusCode.OK, rispostaNotifiche.StatusCode);
                using var jsonNotifiche = JsonDocument.Parse(await rispostaNotifiche.Content.ReadAsStringAsync());
                Assert.Equal(prima + 1, jsonNotifiche.RootElement.GetProperty("nonLette").GetInt32());

                var avvisi = new AvvisiService(db);
                var avvisiPrima = await avvisi.ContaNonLetti(anna.Id);
                await avvisi.Handle(new CreaAvvisoCommand
                {
                    CapogruppoId = anna.Id,
                    Tipo = TipoAvvisoInformativo.MembroAggiuntoAlTeam,
                    Titolo = "Conteggio avvisi",
                    Data = DateTimeOffset.UtcNow
                });

                using var rispostaAvvisi = await capogruppo.GetAsync("/Capogruppo/Avvisi/Conteggio");
                Assert.Equal(HttpStatusCode.OK, rispostaAvvisi.StatusCode);
                using var jsonAvvisi = JsonDocument.Parse(await rispostaAvvisi.Content.ReadAsStringAsync());
                Assert.Equal(avvisiPrima + 1, jsonAvvisi.RootElement.GetProperty("nonLetti").GetInt32());
            }

            Assert.Equal(HttpStatusCode.Redirect, (await supervisore.GetAsync("/Dipendente/Notifiche/Conteggio")).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await capogruppo.GetAsync("/Dipendente/Notifiche/Conteggio")).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await dipendente.GetAsync("/Capogruppo/Avvisi/Conteggio")).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await supervisore.GetAsync("/Capogruppo/Avvisi/Conteggio")).StatusCode);
        }

        [Fact]
        public async Task Aprire_un_avviso_pubblica_l_aggiornamento_del_badge()
        {
            var publisher = new RecordingPublisher();
            using var app = App(publisher);
            using var client = await Collegato(app, "anna.conti@portplanner.it");
            Guid avvisoId;

            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var annaId = await db.Dipendenti.Where(d => d.Utente.Email == "anna.conti@portplanner.it")
                    .Select(d => d.Id).SingleAsync();
                var avviso = await new AvvisiService(db).Handle(new CreaAvvisoCommand
                {
                    CapogruppoId = annaId,
                    Tipo = TipoAvvisoInformativo.MembroAggiuntoAlTeam,
                    Titolo = "Avviso da leggere",
                    Data = DateTimeOffset.UtcNow
                });
                avvisoId = avviso.Id;
            }

            var pagina = await client.GetStringAsync("/Capogruppo/Avvisi");
            using var risposta = await client.PostAsync($"/Capogruppo/Avvisi/Apri?id={avvisoId}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = Token(pagina)
                }));

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Contains(publisher.Eventi, evento => evento is AvvisiCambiatiEvent);
        }

        [Fact]
        public async Task Home_capogruppo_Dati_restituisce_il_modello_completo_e_respinge_altri_profili()
        {
            using var app = App();
            using var capogruppo = await Collegato(app, "anna.conti@portplanner.it");
            using var supervisore = await Collegato(app, "mario.rossi@portplanner.it");
            using var dipendente = await Collegato(app, "sara.fontana@portplanner.it");

            var htmlIndex = await capogruppo.GetStringAsync("/Capogruppo/Home");
            var jsonIndex = Regex.Match(htmlIndex,
                "<script type=\"application/json\" id=\"Seed_JSON\">\\s*(.*?)\\s*</script>",
                RegexOptions.Singleline).Groups[1].Value;
            using var modelloIndex = JsonDocument.Parse(jsonIndex);
            using var risposta = await capogruppo.GetAsync("/Capogruppo/Home/Dati");
            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            Assert.Contains("application/json", risposta.Content.Headers.ContentType.MediaType);
            using var json = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            Assert.Equal(
                modelloIndex.RootElement.EnumerateObject().Select(proprieta => proprieta.Name).OrderBy(nome => nome),
                json.RootElement.EnumerateObject().Select(proprieta => proprieta.Name).OrderBy(nome => nome));
            foreach (var chiave in new[]
            {
                "sitiAdesso", "griglia", "prossimoTurno", "adessoInTurno", "daPianificare", "urlDati"
            })
                Assert.True(json.RootElement.TryGetProperty(chiave, out _), $"Chiave mancante: {chiave}");

            Assert.Equal(HttpStatusCode.Redirect, (await supervisore.GetAsync("/Capogruppo/Home/Dati")).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await dipendente.GetAsync("/Capogruppo/Home/Dati")).StatusCode);
        }

        [Fact]
        public async Task Le_azioni_assenze_pubblicano_notifica_e_home_solo_dopo_il_successo()
        {
            var publisher = new RecordingPublisher();
            using var app = App(publisher);
            using var client = await Collegato(app, "mario.rossi@portplanner.it");
            var tokenPage = await client.GetStringAsync("/Supervisore/Assenze");
            var dipendenteId = await DipendenteSaraId(app);

            var approvazione = await CreaRichiesta(app, dipendenteId);
            await AssertPubblicaAssenza(client, tokenPage, publisher, "Approva",
                new { assenzaId = approvazione.Id }, dipendenteId);

            var rifiuto = await CreaRichiesta(app, dipendenteId);
            await AssertPubblicaAssenza(client, tokenPage, publisher, "Rifiuta",
                new { assenzaId = rifiuto.Id, motivo = "Test" }, dipendenteId);

            var annullamento = await CreaRichiesta(app, dipendenteId);
            using (var scope = app.Services.CreateScope())
            {
                var servizio = scope.ServiceProvider.GetRequiredService<AssenzeService>();
                await servizio.Handle(new ApprovaAssenzaCommand
                {
                    AssenzaId = annullamento.Id,
                    DecisoreId = await SupervisoreId(app),
                    Istante = DateTimeOffset.UtcNow
                });
            }
            await AssertPubblicaAssenza(client, tokenPage, publisher, "AnnullaDecisione",
                new
                {
                    assenzaId = annullamento.Id,
                    statoPrima = (int)StatoAssenza.InAttesa,
                    statoDopo = (int)StatoAssenza.Approvata
                }, dipendenteId);

            var dal = new DateOnly(2045, 1, 1);
            await AssertPubblicaAssenza(client, tokenPage, publisher, "RegistraMalattia",
                new { dipendenteId, dal, al = dal.AddDays(1), motivo = "Test" }, dipendenteId);

            foreach (var (azione, corpo) in new (string, object)[]
            {
                ("Approva", new { assenzaId = Guid.NewGuid() }),
                ("Rifiuta", new { assenzaId = Guid.NewGuid(), motivo = "" }),
                ("AnnullaDecisione", new { assenzaId = (await CreaRichiesta(app, dipendenteId)).Id,
                    statoPrima = (int)StatoAssenza.InAttesa, statoDopo = (int)StatoAssenza.Approvata }),
                ("RegistraMalattia", new { dipendenteId, dal = dal.AddDays(2), al = dal, motivo = "" })
            })
            {
                publisher.Pulisci();
                using var risposta = await PostJson(client, tokenPage, $"/Supervisore/Assenze/{azione}", corpo);
                Assert.Equal(HttpStatusCode.BadRequest, risposta.StatusCode);
                Assert.Empty(publisher.Eventi);
            }
        }

        [Fact]
        public async Task Cambio_contratto_pubblica_la_notifica_per_il_dipendente_interessato()
        {
            var publisher = new RecordingPublisher();
            using var app = App(publisher);
            using var client = await Collegato(app, "mario.rossi@portplanner.it");
            var id = await DipendenteSaraId(app);
            var (pagina, versione) = await PaginaCambioContratto(client, id);
            var prima = await ContaNotificheNonLette(app, id);

            using var risposta = await CambiaContratto(client, id, pagina, versione);

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Equal(prima + 1, await ContaNotificheNonLette(app, id));
            Assert.Contains(publisher.Eventi, evento =>
                evento is NotificheCambiateEvent notifica && notifica.DipendenteId == id);
        }

        [Fact]
        public async Task Annullamento_cambio_contratto_pubblica_la_notifica_per_il_dipendente_interessato()
        {
            var publisher = new RecordingPublisher();
            using var app = App(publisher);
            using var client = await Collegato(app, "mario.rossi@portplanner.it");
            var id = await DipendenteSaraId(app);
            var (pagina, versione) = await PaginaCambioContratto(client, id);
            var prima = await ContaNotificheNonLette(app, id);
            using var cambio = await CambiaContratto(client, id, pagina, versione);
            Assert.Equal(HttpStatusCode.Redirect, cambio.StatusCode);
            Assert.Equal(prima + 1, await ContaNotificheNonLette(app, id));
            publisher.Pulisci();

            using var annulla = await client.PostAsync($"/Supervisore/Utenti/AnnullaCambioContratto?id={id}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = Token(pagina)
                }));

            Assert.Equal(HttpStatusCode.Redirect, annulla.StatusCode);
            Assert.Equal(prima, await ContaNotificheNonLette(app, id));
            Assert.Contains(publisher.Eventi, evento =>
                evento is NotificheCambiateEvent notifica && notifica.DipendenteId == id);
        }

        [Fact]
        public async Task Cambio_contratto_non_pubblica_su_400_o_operazioni_non_riuscite()
        {
            var publisher = new RecordingPublisher();
            using var app = App(publisher);
            using var client = await Collegato(app, "mario.rossi@portplanner.it");
            var id = await DipendenteSaraId(app);
            var (pagina, _) = await PaginaCambioContratto(client, id);
            var prima = await ContaNotificheNonLette(app, id);

            using var senzaToken = await client.PostAsync($"/Supervisore/Utenti/CambiaContratto?id={id}",
                new FormUrlEncodedContent(new Dictionary<string, string>()));
            Assert.Equal(HttpStatusCode.BadRequest, senzaToken.StatusCode);
            Assert.Empty(publisher.Eventi);

            using var cambioErrato = await CambiaContratto(client, id, pagina, "versione-non-valida");
            Assert.Equal(HttpStatusCode.Redirect, cambioErrato.StatusCode);
            Assert.Empty(publisher.Eventi);
            Assert.Equal(prima, await ContaNotificheNonLette(app, id));

            using var annullaErrato = await client.PostAsync($"/Supervisore/Utenti/AnnullaCambioContratto?id={id}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = Token(pagina)
                }));
            Assert.Equal(HttpStatusCode.Conflict, annullaErrato.StatusCode);
            Assert.Empty(publisher.Eventi);
        }

        private static async Task<(string Pagina, string Versione)> PaginaCambioContratto(HttpClient client, Guid id)
        {
            var pagina = await client.GetStringAsync($"/Supervisore/Utenti/Dettaglio?id={id}");
            var versione = Regex.Match(pagina, "name=\"versione\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
            Assert.False(string.IsNullOrEmpty(versione));
            return (pagina, versione);
        }

        private static Task<HttpResponseMessage> CambiaContratto(
            HttpClient client, Guid id, string pagina, string versione) =>
            client.PostAsync($"/Supervisore/Utenti/CambiaContratto?id={id}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = Token(pagina),
                    ["nuovoTipo"] = nameof(TipoContratto.AChiamata),
                    ["versione"] = versione
                }));

        private static async Task<int> ContaNotificheNonLette(WebApplicationFactory<Program> app, Guid id)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            return await db.Notifiche.CountAsync(notifica => notifica.DipendenteId == id && !notifica.Letto);
        }

        private static ClaimsPrincipal Principale(string ruolo, string dipendenteId = null)
        {
            var claims = new List<Claim> { new(ClaimTypes.Role, ruolo) };
            if (dipendenteId != null)
                claims.Add(new Claim(PortPlannerClaims.DipendenteId, dipendenteId));
            return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        }

        private static async Task<HttpClient> Collegato(WebApplicationFactory<Program> app, string email)
        {
            var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var html = await client.GetStringAsync("/Login/Login");
            var token = Token(html);
            var response = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = DataGenerator.PasswordDiProva,
                ["__RequestVerificationToken"] = token
            }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            return client;
        }

        private static async Task<HttpResponseMessage> PostJson(
            HttpClient client, string paginaToken, string url, object corpo)
        {
            using var richiesta = new HttpRequestMessage(HttpMethod.Post, url);
            richiesta.Headers.Add("RequestVerificationToken", Token(paginaToken));
            richiesta.Content = new StringContent(JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json");
            return await client.SendAsync(richiesta);
        }

        private static string Token(string html) =>
            Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")
                .Groups[1].Value;

        private static async Task<(Guid BarcaId, DateOnly Data, Slot Slot)> TrovaSlotLibero(
            WebApplicationFactory<Program> app)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var data = Orologio.Oggi.AddDays(1);
            var barche = await db.Barche
                .Where(b => b.Arrivo <= data && b.Partenza >= data)
                .OrderBy(b => b.Nome)
                .ToListAsync();

            foreach (var barca in barche)
            foreach (var slot in Enum.GetValues<Slot>())
            {
                var assegnato = await db.AssegnazioniTeam.AnyAsync(a =>
                    a.BarcaId == barca.Id && a.Data == data && a.Slot == slot);
                var bloccato = await db.SlotNonLavorativi.AnyAsync(s =>
                    s.BarcaId == barca.Id && s.Data == data && s.Slot == slot);
                if (!assegnato && !bloccato)
                    return (barca.Id, data, slot);
            }

            throw new InvalidOperationException("Non è stato trovato uno slot libero per il test.");
        }

        private static async Task<(Guid DipendenteId, Guid BarcaId, Guid TeamId, Slot Slot)> TurnoDiSaraOggi(
            WebApplicationFactory<Program> app)
        {
            var dipendenteId = await DipendenteSaraId(app);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var a = await db.AssegnazioniPersone
                .Where(p => p.DipendenteId == dipendenteId && p.AssegnazioneTeam.Data == Orologio.Oggi)
                .Select(p => new { p.AssegnazioneTeam.BarcaId, p.AssegnazioneTeam.TeamId, p.AssegnazioneTeam.Slot })
                .FirstAsync();
            return (dipendenteId, a.BarcaId, a.TeamId, a.Slot);
        }

        private static async Task<Guid> DipendenteSaraId(WebApplicationFactory<Program> app)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            return await db.Dipendenti.Where(d => d.Utente.Email == "sara.fontana@portplanner.it")
                .Select(d => d.Id).SingleAsync();
        }

        private static async Task<Guid> SupervisoreId(WebApplicationFactory<Program> app)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            return await db.Utenti.Where(u => u.IsSupervisore).Select(u => u.Id).SingleAsync();
        }

        private static async Task<AssenzaDTO> CreaRichiesta(WebApplicationFactory<Program> app, Guid dipendenteId)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var dipendente = await db.Dipendenti.Include(d => d.Utente).SingleAsync(d => d.Id == dipendenteId);
            var dal = new DateOnly(2044, 1, 1).AddDays(Interlocked.Increment(ref _giorniRichiesta) * 2);
            return await new AssenzeService(db).Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendenteId,
                Tipo = TipoAssenza.Ferie,
                Dal = dal,
                Al = dal.AddDays(1),
                RichiedenteId = dipendente.UtenteId,
                Istante = DateTimeOffset.UtcNow
            });
        }

        private static async Task AssertPubblicaAssenza(
            HttpClient client, string tokenPage, RecordingPublisher publisher,
            string azione, object corpo, Guid dipendenteId)
        {
            publisher.Pulisci();
            using var risposta = await PostJson(client, tokenPage, $"/Supervisore/Assenze/{azione}", corpo);
            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            Assert.Contains(publisher.Eventi, evento =>
                evento is NotificheCambiateEvent notifica && notifica.DipendenteId == dipendenteId);
            Assert.Contains(publisher.Eventi, evento => evento is HomeAggiornataEvent);
        }

        private sealed class RecordingPublisher : IPublishDomainEvents
        {
            public List<object> Eventi { get; } = new();
            public bool Lancia { get; set; }

            public Task Publish(object evnt)
            {
                if (Lancia)
                    throw new InvalidOperationException("Publisher non disponibile.");
                Eventi.Add(evnt);
                return Task.CompletedTask;
            }

            public void Pulisci() => Eventi.Clear();
        }
    }
}
