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
using PortPlanner.Web;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    // La 2.1 del supervisore passando da HTTP: pagina, pannello dei candidati e comandi.
    public sealed class GestioneSlotWebTests : IDisposable
    {
        private const string Pagina = "/Supervisore/GestioneSlot";
        private const string Supervisore = "mario.rossi@portplanner.it";
        private const string Capogruppo = "anna.conti@portplanner.it";

        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;
        private readonly IServiceScope _scope;
        private readonly PortPlannerDbContext _db;

        // Un database tutto suo: due app avviate insieme su quello predefinito possono seminarlo due volte.
        public GestioneSlotWebTests()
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

        // Il turno del Team 2 imposto dal supervisore fra due giorni: Neri, Moro e Riva.
        private async Task<AssegnazioneTeam> Turno()
        {
            var data = Orologio.Oggi.AddDays(2);
            return await _db.AssegnazioniTeam
                .AsNoTracking()
                .SingleAsync(a => a.Barca.Nome == "Barca A" && a.Data == data && a.Slot == Slot.Dalle12Alle18);
        }

        private async Task<Guid> Persona(string cognome) =>
            await _db.Dipendenti.Where(d => d.Utente.Cognome == cognome).Select(d => d.Id).SingleAsync();

        private async Task<List<Guid>> NelTurno(Guid turnoId) =>
            await _db.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.AssegnazioneTeamId == turnoId)
                .Select(p => p.DipendenteId)
                .OrderBy(id => id)
                .ToListAsync();

        private static string Indirizzo(AssegnazioneTeam turno) =>
            $"barcaId={turno.BarcaId}&data={turno.Data:yyyy-MM-dd}&slot={(int)turno.Slot}";

        private static Dictionary<string, object> Comando(AssegnazioneTeam turno) => new()
        {
            ["barcaId"] = turno.BarcaId,
            ["data"] = turno.Data.ToString("yyyy-MM-dd"),
            ["slot"] = (int)turno.Slot,
            ["teamAttualeId"] = turno.TeamId
        };

        private static string Gettone(string html) =>
            Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

        private async Task<HttpClient> Collegato(string email)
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

        private static async Task<HttpResponseMessage> Invia(HttpClient client, string azione, object corpo, string gettone)
        {
            using var richiesta = new HttpRequestMessage(HttpMethod.Post, $"{Pagina}/{azione}") { Content = JsonContent.Create(corpo) };
            if (gettone != null)
                richiesta.Headers.Add("RequestVerificationToken", gettone);
            return await client.SendAsync(richiesta);
        }

        [Fact]
        public async Task La_pagina_e_il_pannello_si_aprono_con_le_parti_comuni()
        {
            var turno = await Turno();
            using var client = await Collegato(Supervisore);

            var pagina = await client.GetStringAsync($"{Pagina}?{Indirizzo(turno)}");
            var pannello = await client.GetStringAsync(
                $"{Pagina}/Candidati?{Indirizzo(turno)}&ruolo=0&sostituzione=false&altriTeam=false");
            using var script = await client.GetAsync("/js/componenti/pp-gestione-slot.js");

            Assert.Contains("/js/componenti/pp-gestione-slot.js", pagina);
            Assert.Contains("Patente", pagina);
            Assert.Contains("data-scegli=", pannello);
            Assert.Contains("Patente", pannello);
            Assert.Equal(HttpStatusCode.OK, script.StatusCode);
        }

        [Fact]
        public async Task Aggiungi_rimuovi_sostituisci_e_annulla_cambiano_il_turno()
        {
            var turno = await Turno();
            var riva = await Persona("Riva");
            var fontana = await Persona("Fontana");
            var iniziali = await NelTurno(turno.Id);
            using var client = await Collegato(Supervisore);
            var gettone = Gettone(await client.GetStringAsync($"{Pagina}?{Indirizzo(turno)}"));

            var aggiunta = Comando(turno);
            aggiunta["dipendenteId"] = fontana;
            aggiunta["ruolo"] = (int)Ruolo.Operaio;
            using var aggiunto = await Invia(client, "Aggiungi", aggiunta, gettone);
            Assert.Equal(HttpStatusCode.OK, aggiunto.StatusCode);
            Assert.Contains(fontana, await NelTurno(turno.Id));

            var rimozione = Comando(turno);
            rimozione["dipendenteId"] = fontana;
            using var rimosso = await Invia(client, "Rimuovi", rimozione, gettone);
            Assert.Equal(HttpStatusCode.OK, rimosso.StatusCode);
            Assert.Equal(iniziali, await NelTurno(turno.Id));

            var sostituzione = Comando(turno);
            sostituzione["esceId"] = riva;
            sostituzione["entraId"] = fontana;
            using var sostituito = await Invia(client, "Sostituisci", sostituzione, gettone);
            Assert.Equal(HttpStatusCode.OK, sostituito.StatusCode);
            Assert.DoesNotContain(riva, await NelTurno(turno.Id));
            var esito = await sostituito.Content.ReadFromJsonAsync<JsonElement>();

            var annullo = Comando(turno);
            foreach (var campo in new[] { "entrato", "uscito", "richiestaIds", "avvisiIds" })
                annullo[campo] = esito.GetProperty(campo);
            using var annullato = await Invia(client, "Annulla", annullo, gettone);
            Assert.Equal(HttpStatusCode.OK, annullato.StatusCode);
            Assert.Equal(iniziali, await NelTurno(turno.Id));
        }

        [Fact]
        public async Task Una_regola_violata_risponde_400_con_il_messaggio()
        {
            var turno = await Turno();
            using var client = await Collegato(Supervisore);
            var gettone = Gettone(await client.GetStringAsync($"{Pagina}?{Indirizzo(turno)}"));
            var aggiunta = Comando(turno);
            aggiunta["dipendenteId"] = await Persona("Riva");
            aggiunta["ruolo"] = (int)Ruolo.Operaio;

            using var risposta = await Invia(client, "Aggiungi", aggiunta, gettone);

            Assert.Equal(HttpStatusCode.BadRequest, risposta.StatusCode);
            var problema = await risposta.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Contains("è già nello slot", problema.GetProperty("errore").GetString());
        }

        [Theory]
        [InlineData("Aggiungi")]
        [InlineData("Sostituisci")]
        [InlineData("Rimuovi")]
        [InlineData("Annulla")]
        public async Task I_comandi_vogliono_l_antiforgery_e_il_profilo_supervisore(string azione)
        {
            var turno = await Turno();
            var iniziali = await NelTurno(turno.Id);
            var corpo = Comando(turno);
            corpo["dipendenteId"] = await Persona("Riva");
            using var supervisore = await Collegato(Supervisore);
            using var capogruppo = await Collegato(Capogruppo);
            var gettone = Gettone(await capogruppo.GetStringAsync("/Capogruppo/Home"));

            using var senzaGettone = await Invia(supervisore, azione, corpo, null);
            using var altroProfilo = await Invia(capogruppo, azione, corpo, gettone);

            Assert.Equal(HttpStatusCode.BadRequest, senzaGettone.StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, altroProfilo.StatusCode);
            Assert.Contains("/AccessoNegato/Index", altroProfilo.Headers.Location.OriginalString);
            Assert.Equal(iniziali, await NelTurno(turno.Id));
        }
    }
}
