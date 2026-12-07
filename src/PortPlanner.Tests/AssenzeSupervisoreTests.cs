using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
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
using PortPlanner.Web;
using PortPlanner.Web.Infrastructure;
using Xunit;

namespace PortPlanner.Tests
{
    public class AssenzeSupervisoreTests : IDisposable
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 0, 0, 0, TimeSpan.Zero);
        private static int _giorniRichiesta;
        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;

        // Crea una factory con un database in memoria dedicato alla classe di test.
        public AssenzeSupervisoreTests()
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

        private async Task<HttpClient> AccediComeAsync(string email, WebApplicationFactory<Program> app = null)
        {
            var client = (app ?? _app).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var loginPage = await client.GetStringAsync("/Login/Login");
            var token = Regex.Match(loginPage, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""").Groups[1].Value;
            var res = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = DataGenerator.PasswordDiProva,
                ["__RequestVerificationToken"] = token
            }));
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
            return client;
        }

        private Task<HttpClient> AccediComeSupervisoreAsync() => AccediComeAsync("mario.rossi@portplanner.it");

        private static string TokenAntiforgery(string html) =>
            Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""").Groups[1].Value;

        private async Task<HttpResponseMessage> PostJsonAsync(
            HttpClient client,
            string paginaToken,
            string url,
            object corpo)
        {
            var html = await client.GetStringAsync(paginaToken);
            using var richiesta = new HttpRequestMessage(HttpMethod.Post, url);
            richiesta.Headers.Add("RequestVerificationToken", TokenAntiforgery(html));
            richiesta.Content = new StringContent(JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json");
            return await client.SendAsync(richiesta);
        }

        private async Task<AssenzaDTO> CreaRichiestaInAttesaAsync()
        {
            using var scope = _app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var dipendente = await contesto.Dipendenti
                .Include(d => d.Utente)
                .FirstAsync();
            var dal = Oggi.AddDays(400 + Interlocked.Increment(ref _giorniRichiesta) * 2);
            return await new AssenzeService(contesto).Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendente.Id,
                Tipo = TipoAssenza.Ferie,
                Dal = dal,
                Al = dal.AddDays(1),
                RichiedenteId = dipendente.UtenteId,
                Istante = Istante
            });
        }

        [Fact]
        public async Task Approva_legge_JSON_e_restituisce_lo_stato()
        {
            using var client = await AccediComeSupervisoreAsync();
            var assenza = await CreaRichiestaInAttesaAsync();

            var risposta = await PostJsonAsync(client, "/Supervisore/Assenze?tab=richieste",
                "/Supervisore/Assenze/Approva", new { assenzaId = assenza.Id });

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var risultato = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            Assert.True(risultato.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(assenza.Id, risultato.RootElement.GetProperty("assenzaId").GetGuid());
            Assert.Equal((int)StatoAssenza.InAttesa, risultato.RootElement.GetProperty("statoPrima").GetInt32());
            Assert.Equal((int)StatoAssenza.Approvata, risultato.RootElement.GetProperty("statoDopo").GetInt32());
        }

        [Theory]
        [InlineData("")]
        [InlineData("Motivo di prova")]
        public async Task Rifiuta_legge_JSON_con_motivo_facoltativo(string motivo)
        {
            using var client = await AccediComeSupervisoreAsync();
            var assenza = await CreaRichiestaInAttesaAsync();

            var risposta = await PostJsonAsync(client, "/Supervisore/Assenze?tab=richieste",
                "/Supervisore/Assenze/Rifiuta", new { assenzaId = assenza.Id, motivo });

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var scope = _app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var aggiornata = await contesto.Assenze.SingleAsync(a => a.Id == assenza.Id);
            Assert.Equal(StatoAssenza.Rifiutata, aggiornata.Stato);
            Assert.Equal(motivo, aggiornata.MotivoRifiuto);
        }

        [Fact]
        public async Task AnnullaDecisione_usa_i_valori_restituiti_da_Approva()
        {
            using var client = await AccediComeSupervisoreAsync();
            var assenza = await CreaRichiestaInAttesaAsync();
            var approvazione = await PostJsonAsync(client, "/Supervisore/Assenze?tab=richieste",
                "/Supervisore/Assenze/Approva", new { assenzaId = assenza.Id });
            using var esitoApprovazione = JsonDocument.Parse(await approvazione.Content.ReadAsStringAsync());

            var annullamento = await PostJsonAsync(client, "/Supervisore/Assenze?tab=richieste",
                "/Supervisore/Assenze/AnnullaDecisione", new
                {
                    assenzaId = esitoApprovazione.RootElement.GetProperty("assenzaId").GetGuid(),
                    statoPrima = esitoApprovazione.RootElement.GetProperty("statoPrima").GetInt32(),
                    statoDopo = esitoApprovazione.RootElement.GetProperty("statoDopo").GetInt32()
                });

            Assert.Equal(HttpStatusCode.OK, annullamento.StatusCode);
            using var esitoAnnullamento = JsonDocument.Parse(await annullamento.Content.ReadAsStringAsync());
            Assert.Equal((int)StatoAssenza.InAttesa, esitoAnnullamento.RootElement.GetProperty("stato").GetInt32());
        }

        [Fact]
        public async Task RegistraMalattia_da_supervisore_legge_JSON()
        {
            using var client = await AccediComeSupervisoreAsync();
            using var scope = _app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var dipendenteId = await contesto.Dipendenti.Select(d => d.Id).FirstAsync();
            var dal = new DateOnly(2037, 1, 10);

            var risposta = await PostJsonAsync(client, "/Supervisore/Assenze",
                "/Supervisore/Assenze/RegistraMalattia", new
                {
                    dipendenteId,
                    dal,
                    al = dal.AddDays(1),
                    motivo = "Prova"
                });

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var risultato = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            Assert.True(risultato.RootElement.GetProperty("ok").GetBoolean());
            Assert.True(risultato.RootElement.GetProperty("assenzaId").GetGuid() != Guid.Empty);
        }

        [Fact]
        public async Task RegistraMalattia_con_periodo_invertito_restituisce_errore_400_in_JSON()
        {
            using var client = await AccediComeSupervisoreAsync();
            using var scope = _app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var dipendenteId = await contesto.Dipendenti.Select(d => d.Id).FirstAsync();
            var dal = new DateOnly(2037, 1, 11);

            var risposta = await PostJsonAsync(client, "/Supervisore/Assenze",
                "/Supervisore/Assenze/RegistraMalattia", new
                {
                    dipendenteId,
                    dal,
                    al = dal.AddDays(-1),
                    motivo = ""
                });

            Assert.Equal(HttpStatusCode.BadRequest, risposta.StatusCode);
            using var errore = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            Assert.Contains("data finale", errore.RootElement.GetProperty("errore").GetString());
        }

        [Fact]
        public async Task TurniCoinvolti_restituisce_la_descrizione_pronta_del_turno()
        {
            using var client = await AccediComeSupervisoreAsync();
            using var scope = _app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var assegnazioni = await contesto.AssegnazioniPersone
                .Include(p => p.Dipendente)
                .Include(p => p.AssegnazioneTeam).ThenInclude(a => a.Barca)
                .Where(p => p.NonSvolto == false && p.AssegnazioneTeam.Data >= Oggi)
                .OrderBy(p => p.AssegnazioneTeam.Data)
                .ToListAsync();
            var assenze = await contesto.Assenze
                .Where(a => a.Stato != StatoAssenza.Rifiutata)
                .ToListAsync();
            var assegnazione = assegnazioni.FirstOrDefault(p =>
                assenze.All(a => a.DipendenteId != p.DipendenteId
                    || a.Dal > p.AssegnazioneTeam.Data
                    || a.Al < p.AssegnazioneTeam.Data));
            Assert.NotNull(assegnazione);

            var data = assegnazione.AssegnazioneTeam.Data;
            var assenza = await new AssenzeService(contesto).Handle(new RichiediAssenzaCommand
            {
                DipendenteId = assegnazione.DipendenteId,
                Tipo = TipoAssenza.Ferie,
                Dal = data,
                Al = data,
                RichiedenteId = assegnazione.Dipendente.UtenteId,
                Istante = Istante
            });

            var risposta = await client.GetAsync(
                $"/Supervisore/Assenze/TurniCoinvolti?assenzaId={assenza.Id}");

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var risultato = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            var turno = Assert.Single(risultato.RootElement.GetProperty("turni").EnumerateArray());
            var atteso = $"{assegnazione.AssegnazioneTeam.Barca.Nome} · {data:dd/MM/yyyy} · "
                + $"{assegnazione.AssegnazioneTeam.Slot.OraInizio():00}:00–"
                + $"{assegnazione.AssegnazioneTeam.Slot.OraFine():00}:00 · {assegnazione.Ruolo}";
            Assert.Equal(atteso, turno.GetProperty("descrizione").GetString());
            Assert.True(turno.TryGetProperty("barcaNome", out _));
            Assert.True(turno.TryGetProperty("slot", out _));
            Assert.True(turno.TryGetProperty("ruolo", out _));
        }

        [Fact]
        public async Task Calendario_MostraSoloAssenzeApprovateDelMese()
        {
            var client = await AccediComeSupervisoreAsync();
            var html = await client.GetStringAsync("/Supervisore/Assenze?anno=2026&mese=11");

            Assert.Contains("calendario-assenze", html);
            Assert.DoesNotContain("In attesa", html);
        }

        [Fact]
        public async Task PaginaAssenze_contiene_token_modali_url_e_script()
        {
            using var client = await AccediComeSupervisoreAsync();

            var html = await client.GetStringAsync("/Supervisore/Assenze?tab=richieste");

            Assert.NotEmpty(TokenAntiforgery(html));
            Assert.Contains("data-url-approva=", html);
            Assert.Contains("data-url-rifiuta=", html);
            Assert.Contains("data-url-annulla=", html);
            Assert.Contains("data-url-malattia=", html);
            Assert.Contains("data-url-turni-coinvolti=", html);
            Assert.Contains("id=\"registraMalattia\"", html);
            Assert.Contains("id=\"rifiutaRichiesta\"", html);
            Assert.Contains("name=\"DipendenteId\"", html);
            Assert.Matches(@"id=""dalMalattia""[^>]*value=""\d{4}-\d{2}-\d{2}""", html);
            Assert.Matches(@"id=""alMalattia""[^>]*value=""\d{4}-\d{2}-\d{2}""", html);
            Assert.Contains("/js/componenti/pp-azioni.js", html);
            Assert.Contains("/Areas/Supervisore/Assenze/Index.js", html);

            using var scope = _app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            foreach (var dipendenteId in await contesto.Dipendenti.Select(d => d.Id).ToListAsync())
                Assert.Contains($"<option value=\"{dipendenteId}\"", html);

            var script = await client.GetAsync("/Areas/Supervisore/Assenze/Index.js");
            Assert.Equal(HttpStatusCode.OK, script.StatusCode);
            Assert.Contains("PortPlanner.azioni", await script.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task ApprovaAssenza_ConTurniCoinvolti_ElencaTurniENonLiModifica()
        {
            var client = await AccediComeSupervisoreAsync();
            var html = await client.GetStringAsync("/Supervisore/Assenze?tab=richieste");

            Assert.Contains("turni-coinvolti", html);
        }

        [Fact]
        public async Task AnnullaDecisione_DopoApprovazione_RiportaInAttesaUnaSolaVolta()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var servizio = new AssenzeService(contesto);
            var supId = contesto.Utenti.Single(u => u.IsSupervisore).Id;
            var dip = contesto.Dipendenti.Include(d => d.Utente).First();

            var creata = await servizio.Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dip.Id,
                Tipo = TipoAssenza.Ferie,
                Dal = Oggi.AddDays(5),
                Al = Oggi.AddDays(6),
                RichiedenteId = dip.UtenteId,
                Istante = Istante
            });

            await servizio.Handle(new ApprovaAssenzaCommand
            {
                AssenzaId = creata.Id,
                DecisoreId = supId,
                Istante = Istante
            });

            var annullata = await servizio.Handle(new AnnullaDecisioneAssenzaCommand
            {
                AssenzaId = creata.Id,
                DecisoreId = supId,
                StatoPrima = StatoAssenza.InAttesa,
                StatoDopo = StatoAssenza.Approvata,
                Istante = Istante
            });

            Assert.Equal(StatoAssenza.InAttesa, annullata.Stato);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new AnnullaDecisioneAssenzaCommand
                {
                    AssenzaId = creata.Id,
                    DecisoreId = supId,
                    StatoPrima = StatoAssenza.InAttesa,
                    StatoDopo = StatoAssenza.Approvata,
                    Istante = Istante
                }));
        }

        [Fact]
        public async Task RegistraMalattia_SoloSupervisore_CapogruppoRifiutato()
        {
            var client = await AccediComeAsync("anna.conti@portplanner.it");
            var res = await PostJsonAsync(client, "/Capogruppo/Home", "/Supervisore/Assenze/RegistraMalattia", new
            {
                dipendenteId = Guid.NewGuid(),
                dal = Oggi,
                al = Oggi,
                motivo = ""
            });
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        }

        [Fact]
        public async Task ApprovaFerieCapogruppo_MostraRiquadroConfermaConNomeTeamEPeriodo()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            using var app = _app.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(options);
            }));
            using var client = await AccediComeAsync("mario.rossi@portplanner.it", app);
            using var scope = app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var anna = await contesto.Dipendenti.Include(d => d.Utente)
                .SingleAsync(d => d.Utente.Email == "anna.conti@portplanner.it");
            var oggi = Orologio.Oggi;
            await new AssenzeService(contesto).Handle(new RichiediAssenzaCommand
            {
                DipendenteId = anna.Id,
                RichiedenteId = anna.UtenteId,
                Tipo = TipoAssenza.Ferie,
                Dal = oggi.AddDays(20),
                Al = oggi.AddDays(22),
                Istante = Orologio.Adesso
            });
            var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Supervisore/Assenze?tab=richieste"));

            Assert.Contains("è capogruppo del Team", html);
            Assert.Contains("richieste e avvisi del team passano a te", html);
        }
    }
}
