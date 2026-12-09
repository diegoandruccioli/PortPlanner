using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    public sealed class GestioneBarcaWebTests : IDisposable
    {
        private const string Supervisore = "mario.rossi@portplanner.it";
        private const string Capogruppo = "anna.conti@portplanner.it";
        private const string Dipendente = "sara.fontana@portplanner.it";
        private const string Pagina = "/Supervisore/GestioneBarca";
        private const string Pianifica = "/Capogruppo/GestioneBarca";
        private const string AltroCapogruppo = "luisa.bianchi@portplanner.it";
        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;
        private readonly IServiceScope _scope;
        private readonly PortPlannerDbContext _db;
        private readonly Barca _barca;
        private readonly Guid _team;
        private DateTimeOffset _ora = DateTimeOffset.UtcNow;

        public GestioneBarcaWebTests()
        {
            var opzioni = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
            _app = _fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(opzioni);
                services.RemoveAll<AnnullaSlotStore>();
                services.AddSingleton(new AnnullaSlotStore(() => _ora));
            }));
            _scope = _app.Services.CreateScope();
            _db = _scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var giorno = Orologio.Oggi.AddDays(20);
            _barca = new Barca { Nome = "Barca R6", SitoId = _db.Siti.First().Id, Arrivo = giorno, Partenza = giorno.AddDays(1) };
            _team = _db.Team.Single(t => t.Nome == "Team 2").Id;
            _db.Barche.Add(_barca);
            _db.SaveChanges();
        }

        public void Dispose()
        {
            _scope.Dispose();
            _app.Dispose();
            _fabbrica.Dispose();
        }

        private string Url(string pagina = Pagina) => $"{pagina}?barcaId={_barca.Id}";

        private async Task<HttpClient> Collegato(string email)
        {
            var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var login = await client.GetStringAsync("/Login/Login");
            using var esito = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email, ["Password"] = DataGenerator.PasswordDiProva,
                ["__RequestVerificationToken"] = Campo(login, "value", "name=\"__RequestVerificationToken\"")
            }));
            Assert.Equal(HttpStatusCode.Redirect, esito.StatusCode);
            return client;
        }

        private static string Campo(string html, string attributo, string prefisso = "") =>
            Regex.Match(html, prefisso + "[^>]*" + attributo + "=\"([^\"]*)\"").Groups[1].Value;

        private static string Antiforgery(string html) => Campo(html, "value", "name=\"__RequestVerificationToken\"");

        private static async Task<HttpResponseMessage> Invia(HttpClient client, string percorso, string azione, object dati, string token)
        {
            using var richiesta = new HttpRequestMessage(HttpMethod.Post, $"{percorso}/{azione}") { Content = JsonContent.Create(dati) };
            if (token != null)
                richiesta.Headers.Add("RequestVerificationToken", token);
            return await client.SendAsync(richiesta);
        }

        [Theory]
        [InlineData(Capogruppo)]
        [InlineData(Dipendente)]
        public async Task La_30_supervisore_richiede_il_profilo(string utente)
        {
            using var client = await Collegato(utente);
            Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(Url())).StatusCode);
        }

        [Fact]
        public async Task Il_supervisore_assegna_dal_modal_con_antiforgery_e_annulla_con_un_gettone()
        {
            using var client = await Collegato(Supervisore);
            var html = WebUtility.HtmlDecode(await client.GetStringAsync(Url()));
            Assert.Contains("id=\"home\"", html);
            Assert.Contains("id=\"gestioneBarca\"", html);
            Assert.Contains("Seleziona un team", html);
            Assert.Contains("Blocca giorno", html);
            var token = Antiforgery(html);
            var comando = new
            {
                barcaId = _barca.Id, versione = Campo(html, "data-versione"),
                azione = (int)AzioneGestioneBarca.CambiaGestore, nuovoTeamId = _team
            };
            using var senzaToken = await Invia(client, Pagina, "Modifica", comando, null);
            Assert.Equal(HttpStatusCode.BadRequest, senzaToken.StatusCode);
            using var anteprima = await Invia(client, Pagina, "Anteprima", comando, token);
            Assert.Equal(HttpStatusCode.OK, anteprima.StatusCode);
            Assert.False((await anteprima.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("conferma").GetBoolean());
            using var risposta = await Invia(client, Pagina, "Modifica", comando, token);
            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            var json = await risposta.Content.ReadFromJsonAsync<JsonElement>();
            var gettone = json.GetProperty("gettone").GetString();
            Assert.NotEmpty(gettone);
            Assert.False(json.TryGetProperty("annulla", out _));
            Assert.Equal(_team, _db.GestioniBarche.AsNoTracking().Single(g => g.BarcaId == _barca.Id).TeamGestoreId);

            using var annulla = await Invia(client, Pagina, "Annulla", gettone, token);
            Assert.Equal(HttpStatusCode.OK, annulla.StatusCode);
            Assert.Null(_db.GestioniBarche.AsNoTracking().Single(g => g.BarcaId == _barca.Id).TeamGestoreId);
            using var riuso = await Invia(client, Pagina, "Annulla", gettone, token);
            Assert.Equal(HttpStatusCode.BadRequest, riuso.StatusCode);
        }

        private void AssegnaGestore() => AssegnaGestore(_barca, _team);

        private void AssegnaGestore(Barca barca, Guid team)
        {
            _db.GestioniBarche.Add(new GestioneBarca { BarcaId = barca.Id, TeamGestoreId = team });
            _db.SaveChanges();
        }

        private object DatiScelta(string html) => new
        {
            barcaId = _barca.Id, versione = Campo(html, "data-versione"), data = _barca.Arrivo.PerIndirizzo(),
            slot = (int)Slot.Dalle6Alle12,
            // Il team nel corpo non è considerato, anche quando è diverso da quello autenticato.
            teamId = _db.Team.Single(t => t.Nome == "Team 1").Id
        };

        [Theory]
        [InlineData(Supervisore, "Supervisore", Pagina)]
        [InlineData(Capogruppo, "Capogruppo", Pianifica)]
        public async Task La_30_torna_alla_griglia_di_provenienza_con_lo_stesso_periodo(string utente, string area, string pagina)
        {
            AssegnaGestore();
            using var client = await Collegato(utente);
            var dal = _barca.Arrivo.AddDays(-2).PerIndirizzo();
            var pianificazione = $"/{area}/Pianificazione?dal={dal}";
            var griglia = await client.GetStringAsync(pianificazione);
            var indirizzoBarca = $"{Url(pagina)}&da=pianificazione&dal={dal}";
            Assert.Contains(indirizzoBarca, griglia.Replace("\\u0026", "&"));

            var modal = await client.GetStringAsync(indirizzoBarca);
            Assert.Equal(pianificazione, Campo(modal, "href", "aria-label=\"Chiudi gestione barca\""));
            Assert.Equal(pianificazione, Campo(modal, "data-url-home"));

            var dallaHome = await client.GetStringAsync($"{Url(pagina)}&dal={dal}");
            var home = $"/{area}";
            Assert.Equal(home, Campo(dallaHome, "href", "aria-label=\"Chiudi gestione barca\""));
            Assert.Equal(home, Campo(dallaHome, "data-url-home"));

            var periodoNonValido = await client.GetStringAsync($"{Url(pagina)}&da=pianificazione&dal=boh");
            Assert.Equal($"/{area}/Pianificazione?dal={Orologio.Oggi.PerIndirizzo()}", Campo(periodoNonValido, "data-url-home"));
        }

        [Fact]
        public async Task Il_capogruppo_sceglie_col_team_autenticato_e_ritorna_dalla_21_alla_stessa_barca()
        {
            AssegnaGestore();
            using var client = await Collegato(Capogruppo);
            var modal = WebUtility.HtmlDecode(await client.GetStringAsync(Url(Pianifica)));
            Assert.Contains("Barca assegnata al tuo team", modal);
            Assert.Contains("Da scegliere", modal);
            Assert.DoesNotContain("Blocca giorno", modal);
            Assert.DoesNotContain("teamGestore", modal);
            var token = Antiforgery(modal);
            using var senzaToken = await Invia(client, Pianifica, "Scegli", DatiScelta(modal), null);
            Assert.Equal(HttpStatusCode.BadRequest, senzaToken.StatusCode);
            using var risposta = await Invia(client, Pianifica, "Scegli", DatiScelta(modal), token);
            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            var json = await risposta.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.GetProperty("aggiunto").GetBoolean());
            Assert.False(json.TryGetProperty("annulla", out _));
            var turno = _db.AssegnazioniTeam.Single(t => t.BarcaId == _barca.Id);
            Assert.Equal(_team, turno.TeamId);
            Assert.Equal(OrigineAssegnazione.Capogruppo, turno.Origine);

            modal = WebUtility.HtmlDecode(await client.GetStringAsync(Url(Pianifica)));
            var persone = Regex.Match(modal, "href=\"([^\"]+/GestioneSlot[^\"]+da=barca[^\"]*)\"").Groups[1].Value;
            Assert.NotEmpty(persone);
            var slot = WebUtility.HtmlDecode(await client.GetStringAsync(persone));
            Assert.Contains($"href=\"{Url(Pianifica)}\"", slot);
            Assert.Contains($"{_barca.Nome} · ", slot);
            var dallaHome = await client.GetStringAsync(persone.Replace("&da=barca", ""));
            Assert.DoesNotContain($"href=\"{Url(Pianifica)}\"", dallaHome);
            var esterno = await client.GetStringAsync(persone.Replace("da=barca", "da=https%3A%2F%2Fexample.org"));
            Assert.DoesNotContain("example.org", esterno);
            Assert.DoesNotContain($"href=\"{Url(Pianifica)}\"", esterno);

            var dal = _barca.Arrivo.AddDays(-2).PerIndirizzo();
            var urlDallaPianificazione = $"{Url(Pianifica)}&da=pianificazione&dal={dal}";
            var modalDallaPianificazione = WebUtility.HtmlDecode(await client.GetStringAsync(urlDallaPianificazione));
            var personeConPeriodo = Regex.Match(modalDallaPianificazione, "href=\"([^\"]+/GestioneSlot[^\"]+da=barca[^\"]*)\"").Groups[1].Value;
            Assert.EndsWith($"&dal={dal}", personeConPeriodo);
            var slotConPeriodo = WebUtility.HtmlDecode(await client.GetStringAsync(personeConPeriodo));
            Assert.Contains($"href=\"{urlDallaPianificazione}\"", slotConPeriodo);

            using var esitoUndo = await Invia(client, Pianifica, "Annulla", json.GetProperty("gettone").GetString(), token);
            Assert.Equal(HttpStatusCode.OK, esitoUndo.StatusCode);
            Assert.False(_db.AssegnazioniTeam.Any(t => t.BarcaId == _barca.Id));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Team_inviato_dal_browser_e_gettoni_altrui_o_scaduti_non_superano_i_controlli(bool scaduto)
        {
            AssegnaGestore();
            var altra = new Barca
            {
                Nome = "Altra barca", SitoId = _db.Siti.First(s => s.Id != _barca.SitoId).Id,
                Arrivo = _barca.Arrivo, Partenza = _barca.Partenza
            };
            _db.Barche.Add(altra);
            AssegnaGestore(altra, _db.Team.Single(t => t.Nome == "Team 1").Id);
            using var client = await Collegato(Capogruppo);
            using var estraneo = await Collegato(AltroCapogruppo);
            using var dipendente = await Collegato(Dipendente);
            var modal = await client.GetStringAsync(Url(Pianifica));
            var altroModal = await estraneo.GetStringAsync($"{Pianifica}?barcaId={altra.Id}");
            Assert.Equal(HttpStatusCode.NotFound, (await estraneo.GetAsync(Url(Pianifica))).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await dipendente.GetAsync(Url(Pianifica))).StatusCode);
            var versione = Campo(modal, "data-versione");
            using var nonAutorizzato = await Invia(estraneo, Pianifica, "Scegli", new
            {
                barcaId = _barca.Id, versione, data = _barca.Arrivo.PerIndirizzo(),
                slot = (int)Slot.Dalle6Alle12, teamId = _team
            }, Antiforgery(altroModal));
            Assert.Equal(HttpStatusCode.BadRequest, nonAutorizzato.StatusCode);
            Assert.Contains("La barca non", await nonAutorizzato.Content.ReadAsStringAsync());

            var token = Antiforgery(modal);
            using var risposta = await Invia(client, Pianifica, "Scegli", DatiScelta(modal), token);
            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            var gettone = (await risposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("gettone").GetString();
            var slot = $"/Capogruppo/GestioneSlot?barcaId={_barca.Id}&data={_barca.Arrivo.PerIndirizzo()}&slot=Dalle6Alle12&da=barca";
            Assert.Equal(HttpStatusCode.NotFound, (await estraneo.GetAsync(slot)).StatusCode);

            using var altroUndo = await Invia(estraneo, Pianifica, "Annulla", gettone, Antiforgery(altroModal));
            Assert.Equal(HttpStatusCode.BadRequest, altroUndo.StatusCode);
            if (scaduto)
                _ora += AnnullaSlotStore.Durata;
            using var undo = await Invia(client, Pianifica, "Annulla", gettone, token);
            Assert.Equal(scaduto ? HttpStatusCode.BadRequest : HttpStatusCode.OK, undo.StatusCode);
            using var riuso = await Invia(client, Pianifica, "Annulla", gettone, token);
            Assert.Equal(HttpStatusCode.BadRequest, riuso.StatusCode);
            Assert.Equal(scaduto, _db.AssegnazioniTeam.Any(t => t.BarcaId == _barca.Id));
        }
    }
}
