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
    }
}
