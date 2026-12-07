using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Web;

namespace PortPlanner.Tests
{
    // Verifica le richieste di assenza del dipendente e le relative schermate web.
    public class AssenzeDipendenteTests : IDisposable
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 0, 0, 0, TimeSpan.Zero);
        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;

        // Crea una factory con un database in memoria dedicato alla classe di test.
        public AssenzeDipendenteTests()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            _app = _fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(options);
            }));
        }

        // Rilascia l'applicazione e la factory di test.
        public void Dispose()
        {
            _app.Dispose();
            _fabbrica.Dispose();
        }

        // Crea un contesto di dominio isolato con i dati di prova.
        // Autentica Sara Fontana e restituisce un client senza redirect automatici.
        private async Task<HttpClient> AccediComeSaraAsync()
        {
            var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var login = await client.GetStringAsync("/Login/Login");
            var token = Token(login);
            var risposta = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = "sara.fontana@portplanner.it",
                ["Password"] = DataGenerator.PasswordDiProva,
                ["__RequestVerificationToken"] = token
            }));
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            return client;
        }

        // Estrae il token antifalsificazione da una pagina.
        private static string Token(string html) =>
            Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""").Groups[1].Value;

        // Invia una richiesta autenticata includendo un eventuale identificativo client contraffatto.
        private static async Task<HttpResponseMessage> InviaRichiestaAsync(
            HttpClient client,
            string pagina,
            string tipo,
            string dal,
            string al,
            string motivo,
            string dipendenteId = null)
        {
            var html = await client.GetStringAsync(pagina);
            var campi = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(html),
                ["Tipo"] = tipo,
                ["Dal"] = dal,
                ["Al"] = al,
                ["Motivo"] = motivo
            };
            if (dipendenteId != null)
                campi["DipendenteId"] = dipendenteId;

            return await client.PostAsync("/Dipendente/Assenze/Richiedi", new FormUrlEncodedContent(campi));
        }

        // Una richiesta di permesso con date invertite viene rifiutata dalla schermata.
        [Fact]
        public async Task Permesso_con_data_iniziale_successiva_alla_finale_viene_rifiutato()
        {
            using var client = await AccediComeSaraAsync();

            var risposta = await InviaRichiestaAsync(
                client, "/Dipendente/Assenze/Richiedi", "Permesso", "2037-01-12", "2037-01-10", "");

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            var pagina = risposta.Headers.Location?.OriginalString ?? "/Dipendente/Assenze/Richiedi";
            var html = await client.GetStringAsync(pagina);
            Assert.Contains("La data finale dell'assenza non può precedere", WebUtility.HtmlDecode(html));
        }

        [Theory]
        [InlineData("Ferie", "Vacanza privata")]
        [InlineData("Permesso", "")]
        public async Task Richiesta_invertita_conserva_tipo_e_motivo(string tipo, string motivo)
        {
            using var client = await AccediComeSaraAsync();
            var risposta = await InviaRichiestaAsync(
                client, "/Dipendente/Assenze/Richiedi", tipo, "2037-01-12", "2037-01-10", motivo);

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            var pagina = risposta.Headers.Location!.OriginalString;
            Assert.DoesNotContain("motivo", pagina, StringComparison.OrdinalIgnoreCase);
            var html = await client.GetStringAsync(pagina);
            Assert.Matches($@"<option value=""{tipo}"" selected(?:=""selected"")?>", html);
            Assert.Contains($">{motivo}</textarea>", html);
            Assert.Contains("2037-01-12", html);
            Assert.Contains("2037-01-10", html);
        }

        [Fact]
        public async Task Richiesta_incompleta_conserva_tipo_e_motivo()
        {
            using var client = await AccediComeSaraAsync();
            var risposta = await InviaRichiestaAsync(
                client, "/Dipendente/Assenze/Richiedi", "Ferie", "", "2037-01-10", "Motivo privato");

            var pagina = risposta.Headers.Location!.OriginalString;
            Assert.DoesNotContain("motivo", pagina, StringComparison.OrdinalIgnoreCase);
            var html = await client.GetStringAsync(pagina);
            Assert.Matches(@"<option value=""Ferie"" selected(?:=""selected"")?>", html);
            Assert.Contains(">Motivo privato</textarea>", html);
        }

        [Theory]
        [InlineData("inesistente")]
        [InlineData("999")]
        public async Task Tipo_non_valido_nella_query_viene_ignorato(string tipo)
        {
            using var client = await AccediComeSaraAsync();

            var risposta = await client.GetAsync($"/Dipendente/Assenze/Richiedi?tipo={tipo}");

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            var html = await risposta.Content.ReadAsStringAsync();
            Assert.DoesNotMatch(@"<option value=""(?:Ferie|Permesso)"" selected", html);
            Assert.DoesNotContain("Le date inserite non sono valide.", html);
        }

        // Un dipendente non può richiedere la registrazione di una malattia dalla schermata.
        [Fact]
        public async Task Malattia_richiesta_dal_dipendente_viene_rifiutata()
        {
            using var client = await AccediComeSaraAsync();

            var risposta = await InviaRichiestaAsync(
                client, "/Dipendente/Assenze/Richiedi", "Malattia", "2037-01-10", "2037-01-10", "");

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            var pagina = risposta.Headers.Location?.OriginalString ?? "/Dipendente/Assenze/Richiedi";
            var html = await client.GetStringAsync(pagina);
            Assert.Contains("La malattia va registrata dal supervisore", html);
        }

        // Il servizio rifiuta una richiesta quando richiedente e dipendente non corrispondono.
        [Fact]
        public async Task Richiesta_per_un_altro_dipendente_viene_rifiutata()
        {
            using var client = await AccediComeSaraAsync();
            using (var scope = _app.Services.CreateScope())
            {
                var contestoWeb = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var altroDipendenteId = await contestoWeb.Dipendenti
                    .Where(d => d.Utente.Email != "sara.fontana@portplanner.it")
                    .Select(d => d.Id)
                    .FirstAsync();
                var risposta = await InviaRichiestaAsync(
                    client, "/Dipendente/Assenze/Richiedi", "Ferie", "2037-01-15", "2037-01-15", "", altroDipendenteId.ToString());
                Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
                var creataDalCookie = await contestoWeb.Assenze.SingleAsync(a => a.Dal == new DateOnly(2037, 1, 15));
                Assert.NotEqual(altroDipendenteId, creataDalCookie.DipendenteId);
            }

            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = contesto.Dipendenti.Include(d => d.Utente)
                .Single(d => d.Utente.Email == "sara.fontana@portplanner.it");
            var altroDipendente = contesto.Dipendenti.First(d => d.Id != dipendente.Id);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new AssenzeService(contesto).Handle(new RichiediAssenzaCommand
                {
                    DipendenteId = dipendente.Id,
                    Tipo = TipoAssenza.Ferie,
                    Dal = new DateOnly(2037, 1, 10),
                    Al = new DateOnly(2037, 1, 10),
                    RichiedenteId = altroDipendente.UtenteId,
                    Istante = Istante
                }));
        }

        // Il profilo mostra la card delle assenze del dipendente.
        [Fact]
        public async Task Profilo_mostra_la_card_le_mie_assenze()
        {
            using var client = await AccediComeSaraAsync();

            var html = await client.GetStringAsync("/Dipendente/Profilo");

            Assert.Contains("Le mie assenze", html);
        }

        // Il profilo raggruppa le assenze per stato e non mostra quelle di un'altra persona.
        [Fact]
        public async Task Profilo_raggruppa_le_assenze_per_stato_e_persona()
        {
            using var client = await AccediComeSaraAsync();
            using (var scope = _app.Services.CreateScope())
            {
                var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var altroDipendente = await contesto.Dipendenti
                    .Include(d => d.Utente)
                    .FirstAsync(d => d.Utente.Email != "sara.fontana@portplanner.it");
                await new AssenzeService(contesto).Handle(new RichiediAssenzaCommand
                {
                    DipendenteId = altroDipendente.Id,
                    Tipo = TipoAssenza.Ferie,
                    Dal = new DateOnly(2038, 1, 10),
                    Al = new DateOnly(2038, 1, 10),
                    Motivo = "ALTRO-DIPENDENTE-ONLY",
                    RichiedenteId = altroDipendente.UtenteId,
                    Istante = Istante
                });
            }

            var html = await client.GetStringAsync("/Dipendente/Profilo");

            Assert.Contains("In attesa", html);
            Assert.Contains("Approvata", html);
            Assert.Contains("Rifiutata", html);
            Assert.DoesNotContain("ALTRO-DIPENDENTE-ONLY", html);
        }

        // Il form è disponibile al dipendente e non offre la richiesta di malattia.
        [Fact]
        public async Task Form_richiesta_risponde_e_non_mostra_l_opzione_malattia()
        {
            using var client = await AccediComeSaraAsync();

            var risposta = await client.GetAsync("/Dipendente/Assenze/Richiedi");
            var html = await risposta.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            Assert.Contains("Ferie", html);
            Assert.Contains("Permesso", html);
            Assert.DoesNotContain("Malattia", html);
        }

        // Il form mostra il numero esatto di turni coinvolti nel periodo selezionato.
        [Fact]
        public async Task Form_mostra_il_conteggio_dei_turni_coinvolti()
        {
            using var client = await AccediComeSaraAsync();
            using var scope = _app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var dipendenteId = await contesto.Dipendenti
                .Where(d => d.Utente.Email == "sara.fontana@portplanner.it")
                .Select(d => d.Id)
                .SingleAsync();
            var turni = await contesto.AssegnazioniPersone
                .Where(p => p.DipendenteId == dipendenteId)
                .Select(p => p.AssegnazioneTeam.Data)
                .ToListAsync();
            var dal = turni.Min();
            var al = turni.Max();
            var conteggio = await new AssenzeService(contesto).Query(new TurniCoinvoltiAssenzaQuery
            {
                DipendenteId = dipendenteId,
                Dal = dal,
                Al = al
            });

            var html = await client.GetStringAsync(
                $"/Dipendente/Assenze/Richiedi?dal={dal:yyyy-MM-dd}&al={al:yyyy-MM-dd}");

            Assert.NotEmpty(conteggio);
            Assert.Contains($"{conteggio.Count} turni", html);
        }

        // L'invio crea l'assenza per il richiedente del cookie e mostra il toast di successo.
        [Fact]
        public async Task Post_richiesta_crea_assenza_e_torna_al_profilo_con_toast()
        {
            using var client = await AccediComeSaraAsync();
            var dal = new DateOnly(2037, 2, 10);
            var al = new DateOnly(2037, 2, 11);

            var risposta = await InviaRichiestaAsync(
                client, "/Dipendente/Assenze/Richiedi", "Ferie", dal.ToString("yyyy-MM-dd"), al.ToString("yyyy-MM-dd"), "Vacanza", null);

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Equal("/Dipendente/Profilo", risposta.Headers.Location?.OriginalString);

            var profilo = await client.GetStringAsync("/Dipendente/Profilo");
            Assert.Contains("Richiesta di assenza inviata", profilo);
            using var scope = _app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var assenza = await contesto.Assenze.SingleAsync(a =>
                a.Dal == dal && a.Al == al && a.Motivo == "Vacanza");
            Assert.Equal(StatoAssenza.InAttesa, assenza.Stato);
            Assert.Equal("sara.fontana@portplanner.it", await contesto.Dipendenti
                .Where(d => d.Id == assenza.DipendenteId)
                .Select(d => d.Utente.Email)
                .SingleAsync());
        }

        // Un identificativo inviato dal client non può cambiare il dipendente del cookie.
        [Fact]
        public async Task Post_ignora_il_dipendente_indicato_dal_client()
        {
            using var client = await AccediComeSaraAsync();
            using var scope = _app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var altroDipendenteId = await contesto.Dipendenti
                .Where(d => d.Utente.Email != "sara.fontana@portplanner.it")
                .Select(d => d.Id)
                .FirstAsync();
            var dal = new DateOnly(2037, 3, 10);
            var al = new DateOnly(2037, 3, 10);

            var risposta = await InviaRichiestaAsync(
                client, "/Dipendente/Assenze/Richiedi", "Ferie", dal.ToString("yyyy-MM-dd"),
                al.ToString("yyyy-MM-dd"), "Test cookie", altroDipendenteId.ToString());

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            var assenza = await contesto.Assenze.SingleAsync(a => a.Dal == dal && a.Motivo == "Test cookie");
            Assert.NotEqual(altroDipendenteId, assenza.DipendenteId);
            Assert.Equal("sara.fontana@portplanner.it", await contesto.Dipendenti
                .Where(d => d.Id == assenza.DipendenteId)
                .Select(d => d.Utente.Email)
                .SingleAsync());
        }
    }
}
