using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Web;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    // Chi è già collegato deve avere subito i permessi di adesso, non quelli del momento del login.
    // Ogni test avvia la sua app con un database tutto suo, perché cambia i dati di partenza.
    public sealed class PermessiAggiornatiWebTests : IDisposable
    {
        private const string Capogruppo = "anna.conti@portplanner.it";
        private const string Dipendente = "sara.fontana@portplanner.it";

        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;

        public PermessiAggiornatiWebTests()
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

        public void Dispose()
        {
            _app.Dispose();
            _fabbrica.Dispose();
        }

        [Fact]
        public async Task Dopo_il_cambio_del_capogruppo_i_permessi_cambiano_senza_un_nuovo_accesso()
        {
            using var vecchio = await Collegato(Capogruppo);
            var (teamId, nuovoEmail) = await AltroMembroDelTeam(Capogruppo);
            using var nuovo = await Collegato(nuovoEmail);
            Assert.Equal(HttpStatusCode.OK, (await vecchio.GetAsync("/Capogruppo/Home")).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await nuovo.GetAsync("/Capogruppo/Home")).StatusCode);

            await Modifica(async db =>
            {
                var team = await db.Team.SingleAsync(t => t.Id == teamId);
                team.CapogruppoId = (await db.Dipendenti.SingleAsync(d => d.Utente.Email == nuovoEmail)).Id;
            });

            using var respinto = await vecchio.GetAsync("/Capogruppo/Home");
            Assert.Equal(HttpStatusCode.Redirect, respinto.StatusCode);
            Assert.Contains("/AccessoNegato/Index", respinto.Headers.Location.OriginalString);
            Assert.Equal(HttpStatusCode.OK, (await nuovo.GetAsync("/Capogruppo/Home")).StatusCode);
        }

        [Fact]
        public async Task Dopo_uno_spostamento_il_cookie_porta_il_team_nuovo()
        {
            using var client = await Collegato(Dipendente);
            Guid destinazione = default;

            await Modifica(async db =>
            {
                var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Email == Dipendente);
                destinazione = await db.Team.Where(t => t.Id != persona.TeamId).Select(t => t.Id).FirstAsync();
                persona.TeamId = destinazione;
            });

            using var risposta = await client.GetAsync("/Dipendente/Turni");

            Assert.Equal(destinazione.ToString(), ClaimNelNuovoCookie(risposta, PortPlannerClaims.TeamId));
        }

        [Fact]
        public async Task La_barra_laterale_del_capogruppo_mostra_il_team_anche_dopo_un_cambio_di_nome()
        {
            using var capogruppo = await Collegato(Capogruppo);
            using var supervisore = await Collegato("mario.rossi@portplanner.it");

            Assert.Equal("Capogruppo · Team 2", await ProfiloNellaBarra(capogruppo, "/Capogruppo/Home"));
            Assert.Equal("Supervisore", await ProfiloNellaBarra(supervisore, "/Supervisore/Home"));

            await Modifica(async db => (await db.Team.SingleAsync(t => t.Nome == "Team 2")).Nome = "Squadra Nord");

            Assert.Equal("Capogruppo · Squadra Nord", await ProfiloNellaBarra(capogruppo, "/Capogruppo/Home"));
        }

        [Fact]
        public async Task Senza_cambiamenti_il_cookie_non_viene_riscritto()
        {
            using var client = await Collegato(Dipendente);

            using var risposta = await client.GetAsync("/Dipendente/Turni");

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            Assert.DoesNotContain(Cookie(risposta), c => c.StartsWith(".AspNetCore.Cookies="));
        }

        [Fact]
        public async Task Un_account_che_non_e_piu_un_lavoratore_viene_scollegato()
        {
            using var client = await Collegato(Dipendente);

            await Modifica(async db =>
                db.Dipendenti.Remove(await db.Dipendenti.SingleAsync(d => d.Utente.Email == Dipendente)));

            using var risposta = await client.GetAsync("/Dipendente/Turni");

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Contains("/Login/Login", risposta.Headers.Location.OriginalString);
        }

        // La seconda riga sotto il nome, senza i tag.
        private static async Task<string> ProfiloNellaBarra(HttpClient client, string pagina)
        {
            var html = await client.GetStringAsync(pagina);
            var riga = Regex.Match(html, "<span class=\"d-block fw-bold\">[^<]*</span>\\s*<span class=\"d-block\">(.*?)</span>\\s*</span>\\s*</button>",
                RegexOptions.Singleline).Groups[1].Value;
            // Il tag di chiusura dell'ultimo elemento interno resta fuori dal gruppo: i tag si tolgono tutti.
            var testo = WebUtility.HtmlDecode(Regex.Replace(riga, "<[^>]*>?", " "));
            return Regex.Replace(testo, "\\s+", " ").Trim();
        }

        private async Task<HttpClient> Collegato(string email)
        {
            var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            using var risposta = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = DataGenerator.PasswordDiProva,
                ["RememberMe"] = "false",
            }));
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            return client;
        }

        private async Task Modifica(Func<PortPlannerDbContext, Task> modifica)
        {
            using var scope = _app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            await modifica(db);
            await db.SaveChangesAsync();
        }

        private async Task<(Guid TeamId, string Email)> AltroMembroDelTeam(string capogruppo)
        {
            using var scope = _app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var teamId = await db.Dipendenti.Where(d => d.Utente.Email == capogruppo).Select(d => d.TeamId.Value).SingleAsync();
            var email = await db.Dipendenti
                .Where(d => d.TeamId == teamId && d.Utente.Email != capogruppo && d.TipoContratto == TipoContratto.AContratto)
                .Select(d => d.Utente.Email)
                .FirstAsync();
            return (teamId, email);
        }

        private static IEnumerable<string> Cookie(HttpResponseMessage risposta) =>
            risposta.Headers.TryGetValues("Set-Cookie", out var valori) ? valori : Enumerable.Empty<string>();

        private string ClaimNelNuovoCookie(HttpResponseMessage risposta, string tipo)
        {
            var cookie = Assert.Single(Cookie(risposta), c => c.StartsWith(".AspNetCore.Cookies="));
            var valore = Uri.UnescapeDataString(cookie.Split(';')[0].Split('=', 2)[1]);
            var biglietto = _app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(CookieAuthenticationDefaults.AuthenticationScheme)
                .TicketDataFormat.Unprotect(valore);
            return biglietto.Principal.FindFirst(tipo)?.Value;
        }
    }
}
