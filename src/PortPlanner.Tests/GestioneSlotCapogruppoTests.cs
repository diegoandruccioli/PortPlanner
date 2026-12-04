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
            Assert.Contains("data-aggiungi=", pagina);
            Assert.Contains("data-altri=", pagina);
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
            Assert.DoesNotContain("data-rimuovi", riga);
            Assert.DoesNotContain("data-sostituisci", riga);
        }

        private async Task<Guid> Persona(string cognome) =>
            await _db.Dipendenti.Where(d => d.Utente.Cognome == cognome).Select(d => d.Id).SingleAsync();

        private async Task<List<Guid>> NelTurno(AssegnazioneTeam turno) =>
            await _db.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.AssegnazioneTeamId == turno.Id)
                .Select(p => p.DipendenteId)
                .OrderBy(id => id)
                .ToListAsync();

        private static Dictionary<string, object> Comando(AssegnazioneTeam turno) => new()
        {
            ["barcaId"] = turno.BarcaId,
            ["data"] = turno.Data.ToString("yyyy-MM-dd"),
            ["slot"] = (int)turno.Slot
        };

        private static async Task<HttpResponseMessage> Invia(HttpClient client, string azione, object corpo, string gettone)
        {
            using var richiesta = new HttpRequestMessage(HttpMethod.Post, $"{Pagina}/{azione}") { Content = JsonContent.Create(corpo) };
            if (gettone != null)
                richiesta.Headers.Add("RequestVerificationToken", gettone);
            return await client.SendAsync(richiesta);
        }

        private static async Task<JsonElement> Corpo(HttpResponseMessage risposta) =>
            await risposta.Content.ReadFromJsonAsync<JsonElement>();

        [Fact]
        public async Task Il_pannello_contiene_solo_i_membri_del_team()
        {
            var turno = await Turno(2, Slot.Dalle12Alle18);
            using var client = await Collegato();

            var pannello = WebUtility.HtmlDecode(await client.GetStringAsync(
                $"{Pagina}/Candidati?barcaId={turno.BarcaId}&data={turno.Data:yyyy-MM-dd}&slot={turno.Slot}&ruolo=2"));

            Assert.Contains("Sara Fontana", pannello);
            Assert.DoesNotContain("Davide Longo", pannello);
        }

        [Fact]
        public async Task Sostituisce_e_annulla_una_sola_volta_con_il_gettone_del_server()
        {
            var turno = await Turno(2, Slot.Dalle12Alle18);
            var iniziali = await NelTurno(turno);
            var fontana = await Persona("Fontana");
            using var client = await Collegato();
            var antiforgery = Gettone(await client.GetStringAsync(Indirizzo(turno)));
            var corpo = Comando(turno);
            corpo["esceId"] = await Persona("Riva");
            corpo["entraId"] = fontana;

            using var sostituito = await Invia(client, "Sostituisci", corpo, antiforgery);
            Assert.Equal(HttpStatusCode.OK, sostituito.StatusCode);
            var esito = await Corpo(sostituito);
            Assert.Contains(fontana, await NelTurno(turno));
            Assert.False(esito.TryGetProperty("uscito", out _));
            Assert.False(esito.TryGetProperty("richiestaIds", out _));

            var annullo = new { gettone = esito.GetProperty("gettone").GetString() };
            using var annullato = await Invia(client, "Annulla", annullo, antiforgery);
            Assert.Equal(HttpStatusCode.OK, annullato.StatusCode);
            Assert.Equal(iniziali, await NelTurno(turno));

            using var ancora = await Invia(client, "Annulla", annullo, antiforgery);
            Assert.Equal(HttpStatusCode.BadRequest, ancora.StatusCode);
        }

        [Fact]
        public async Task Rimuove_e_aggiunge_un_membro_del_team()
        {
            var turno = await Turno(2, Slot.Dalle12Alle18);
            var riva = await Persona("Riva");
            using var client = await Collegato();
            var antiforgery = Gettone(await client.GetStringAsync(Indirizzo(turno)));
            var corpo = Comando(turno);
            corpo["dipendenteId"] = riva;
            corpo["ruolo"] = (int)Ruolo.Operaio;

            using var rimosso = await Invia(client, "Rimuovi", corpo, antiforgery);
            Assert.Equal(HttpStatusCode.OK, rimosso.StatusCode);
            Assert.DoesNotContain(riva, await NelTurno(turno));

            using var aggiunto = await Invia(client, "Aggiungi", corpo, antiforgery);
            Assert.Equal(HttpStatusCode.OK, aggiunto.StatusCode);
            Assert.Contains(riva, await NelTurno(turno));
        }

        [Theory]
        [InlineData("Aggiungi", false)]
        [InlineData("Rimuovi", true)]
        [InlineData("Sostituisci", false)]
        [InlineData("Sostituisci", true)]
        public async Task Le_persone_di_altri_team_non_si_toccano(string azione, bool esternoNelTurno)
        {
            var turno = await Turno(2, Slot.Dalle12Alle18);
            var longo = await Persona("Longo");
            if (esternoNelTurno)
            {
                _db.AssegnazioniPersone.Add(new AssegnazionePersona
                {
                    AssegnazioneTeamId = turno.Id,
                    DipendenteId = longo,
                    Ruolo = Ruolo.Operaio
                });
                await _db.SaveChangesAsync();
            }
            var iniziali = await NelTurno(turno);
            using var client = await Collegato();
            var antiforgery = Gettone(await client.GetStringAsync(Indirizzo(turno)));
            var corpo = Comando(turno);
            corpo["dipendenteId"] = longo;
            corpo["ruolo"] = (int)Ruolo.Operaio;
            corpo["esceId"] = esternoNelTurno ? longo : await Persona("Riva");
            corpo["entraId"] = esternoNelTurno ? await Persona("Fontana") : longo;
            // Quello che il browser dice sul team non conta.
            corpo["soloDelTeam"] = null;

            using var risposta = await Invia(client, azione, corpo, antiforgery);

            Assert.Equal(HttpStatusCode.BadRequest, risposta.StatusCode);
            Assert.Contains("solo le persone del tuo team", (await Corpo(risposta)).GetProperty("errore").GetString());
            Assert.Equal(iniziali, await NelTurno(turno));
        }

        [Fact]
        public async Task Un_altro_capogruppo_non_tocca_lo_slot_ne_usa_il_gettone()
        {
            var turno = await Turno(2, Slot.Dalle12Alle18);
            var riva = await Persona("Riva");
            var email = await _db.Team.Where(t => t.Nome == "Team 1").Select(t => t.Capogruppo.Utente.Email).SingleAsync();
            using var anna = await Collegato();
            using var altro = await Collegato(email);
            var suo = Gettone(await anna.GetStringAsync(Indirizzo(turno)));
            var altrui = Gettone(await altro.GetStringAsync("/Capogruppo/Home"));
            var corpo = Comando(turno);
            corpo["dipendenteId"] = riva;
            corpo["teamAttualeId"] = turno.TeamId;

            using var respinto = await Invia(altro, "Rimuovi", corpo, altrui);
            Assert.Equal(HttpStatusCode.BadRequest, respinto.StatusCode);
            Assert.Contains(riva, await NelTurno(turno));

            using var rimosso = await Invia(anna, "Rimuovi", corpo, suo);
            var annullo = new { gettone = (await Corpo(rimosso)).GetProperty("gettone").GetString() };
            using var rubato = await Invia(altro, "Annulla", annullo, altrui);
            Assert.Equal(HttpStatusCode.BadRequest, rubato.StatusCode);
            Assert.DoesNotContain(riva, await NelTurno(turno));
        }

        [Theory]
        [InlineData("Aggiungi")]
        [InlineData("Sostituisci")]
        [InlineData("Rimuovi")]
        [InlineData("Annulla")]
        [InlineData("Richiedi")]
        public async Task I_comandi_vogliono_l_antiforgery_e_il_profilo_capogruppo(string azione)
        {
            var turno = await Turno(2, Slot.Dalle12Alle18);
            using var capogruppo = await Collegato();
            using var supervisore = await Collegato("mario.rossi@portplanner.it");
            var antiforgery = Gettone(await supervisore.GetStringAsync(
                $"/Supervisore/GestioneSlot?barcaId={turno.BarcaId}&data={turno.Data:yyyy-MM-dd}&slot={turno.Slot}"));

            using var senzaGettone = await Invia(capogruppo, azione, Comando(turno), null);
            using var altroProfilo = await Invia(supervisore, azione, Comando(turno), antiforgery);

            Assert.Equal(HttpStatusCode.BadRequest, senzaGettone.StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, altroProfilo.StatusCode);
        }

        [Fact]
        public void Il_gettone_scade_e_vale_solo_per_chi_lo_ha_avuto()
        {
            var ora = new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);
            var deposito = new AnnullaSlotStore(() => ora);
            var utente = Guid.NewGuid();
            var comando = new AnnullaPersonaCommand();

            var gettone = deposito.Registra(utente, comando);
            Assert.Null(deposito.Prendi(gettone, Guid.NewGuid()));
            Assert.Same(comando, deposito.Prendi(gettone, utente));
            Assert.Null(deposito.Prendi(gettone, utente));

            var scaduto = deposito.Registra(utente, comando);
            ora += AnnullaSlotStore.Durata;
            Assert.Null(deposito.Prendi(scaduto, utente));
        }
    }
}
