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
using PortPlanner.Web;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    // La 2.1 del capogruppo (Anna Conti, Team 2): quale slot si apre e cosa si vede.
    public sealed class GestioneSlotCapogruppoTests : IDisposable
    {
        private const string Pagina = "/Capogruppo/GestioneSlot";
        private const string Banner = "Slot assegnato dal supervisore";

        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;
        private readonly IServiceScope _scope;
        private readonly PortPlannerDbContext _db;

        // Un database tutto suo: due app avviate insieme su quello predefinito possono seminarlo due volte.
        public GestioneSlotCapogruppoTests()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            _app = _fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(options);
            }));
            _scope = _app.Services.CreateScope();
            _db = _scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
        }

        public void Dispose()
        {
            _scope.Dispose();
            _app.Dispose();
            _fabbrica.Dispose();
        }

        // I turni di Barca A del seed: il giorno si conta da oggi.
        private async Task<AssegnazioneTeam> Turno(int daOggi, Slot slot)
        {
            var data = Orologio.Oggi.AddDays(daOggi);
            return await _db.AssegnazioniTeam
                .SingleAsync(a => a.Barca.Nome == "Barca A" && a.Data == data && a.Slot == slot);
        }

        private static string Indirizzo(AssegnazioneTeam turno) =>
            $"{Pagina}?barcaId={turno.BarcaId}&data={turno.Data:yyyy-MM-dd}&slot={turno.Slot}";

        private static string Gettone(string html) =>
            Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

        private async Task<HttpClient> Collegato(string email = "anna.conti@portplanner.it")
        {
            var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var accesso = await client.GetStringAsync("/Login/Login");
            using var risposta = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Gettone(accesso),
                ["Email"] = email,
                ["Password"] = DataGenerator.PasswordDiProva,
                ["RememberMe"] = "false"
            }));
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            return client;
        }

        private async Task<string> Testo(AssegnazioneTeam turno)
        {
            using var client = await Collegato();
            return WebUtility.HtmlDecode(await client.GetStringAsync(Indirizzo(turno)));
        }

        [Fact]
        public async Task Lo_slot_imposto_ha_il_banner_e_le_persone_del_team()
        {
            var pagina = await Testo(await Turno(2, Slot.Dalle12Alle18));

            Assert.Contains(Banner, pagina);
            Assert.Contains("Giorgio Neri", pagina);
            Assert.Contains("Gruisti", pagina);
            Assert.Contains((char)160 + "Home", pagina);
            Assert.DoesNotContain("data-aggiungi=", pagina);
        }

        [Fact]
        public async Task Lo_slot_scelto_dal_capogruppo_non_ha_il_banner()
        {
            var pagina = await Testo(await Turno(0, Slot.Dalle6Alle12));

            Assert.Contains("Anna Conti", pagina);
            Assert.DoesNotContain(Banner, pagina);
        }

        [Fact]
        public async Task Lo_slot_di_un_altro_team_non_si_apre()
        {
            var turno = await Turno(0, Slot.Dalle0Alle6);
            using var client = await Collegato();

            using var risposta = await client.GetAsync(Indirizzo(turno));

            Assert.Equal(HttpStatusCode.NotFound, risposta.StatusCode);
        }

        [Theory]
        [InlineData("slot=Dalle18Alle24")]
        [InlineData("slot=9")]
        [InlineData("slot=boh")]
        [InlineData("")]
        public async Task Slot_libero_errato_o_mancante_non_si_apre(string parametro)
        {
            var turno = await Turno(2, Slot.Dalle12Alle18);
            using var client = await Collegato();

            using var risposta = await client.GetAsync(
                $"{Pagina}?barcaId={turno.BarcaId}&data={turno.Data:yyyy-MM-dd}&{parametro}");

            Assert.Equal(HttpStatusCode.NotFound, risposta.StatusCode);
        }

        [Fact]
        public async Task Di_chi_viene_da_un_altro_team_si_vedono_pochi_dati()
        {
            var turno = await Turno(2, Slot.Dalle12Alle18);
            var esterno = await _db.Dipendenti.Include(d => d.Utente).SingleAsync(d => d.Utente.Cognome == "Longo");
            esterno.DataFineContratto = Orologio.Oggi.AddDays(-1);
            _db.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                AssegnazioneTeamId = turno.Id,
                DipendenteId = esterno.Id,
                Ruolo = Ruolo.Operaio
            });
            _db.Assenze.Add(new Assenza
            {
                DipendenteId = esterno.Id,
                Tipo = TipoAssenza.Malattia,
                Dal = turno.Data,
                Al = turno.Data,
                Stato = StatoAssenza.Approvata
            });
            await _db.SaveChangesAsync();

            var pagina = await Testo(turno);
            var riga = pagina[pagina.IndexOf(esterno.Utente.NomeCompleto)..];
            riga = riga[..riga.IndexOf("</li>")];

            Assert.Contains("Team 1", riga);
            Assert.Contains("Assente · turno scoperto", riga);
            Assert.DoesNotContain("malattia", riga);
            Assert.DoesNotContain("Contratto scaduto", riga);
        }
    }
}
