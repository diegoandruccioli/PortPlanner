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
    public sealed partial class RichiesteR8WebTests : IDisposable
    {
        private const string Supervisore = "mario.rossi@portplanner.it";
        private const string Capogruppo = "anna.conti@portplanner.it";
        private const string AltroCapogruppo = "luisa.bianchi@portplanner.it";
        private const string Dipendente = "sara.fontana@portplanner.it";
        private const string PaginaSupervisore = "/Supervisore/Richieste";
        private const string PaginaCapogruppo = "/Capogruppo/Richieste";
        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;
        private readonly IServiceScope _scope;
        private readonly PortPlannerDbContext _db;
        private readonly Barca _barca;
        private readonly DateOnly _oggi = Orologio.Oggi;
        private DateTimeOffset _oraGettoni = new(2026, 11, 17, 9, 0, 0, TimeSpan.Zero);

        public RichiesteR8WebTests()
        {
            var opzioni = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
            _app = _fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(opzioni);
                services.RemoveAll<AnnullaSlotStore>();
                services.AddSingleton(new AnnullaSlotStore(() => _oraGettoni));
            }));
            _scope = _app.Services.CreateScope();
            _db = _scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            _barca = new Barca
            {
                Nome = "Barca R8", Arrivo = _oggi.AddDays(-1), Partenza = _oggi.AddDays(40),
                Sito = new Sito { Nome = "Sito R8", Ordine = 5 }
            };
            _db.Barche.Add(_barca);
            _db.SaveChanges();
        }

        public void Dispose()
        {
            _scope.Dispose();
            _app.Dispose();
            _fabbrica.Dispose();
        }

        private Richiesta Prepara(string cognome, string teamRichiedente, int giorni = 1,
            Slot slot = Slot.Dalle12Alle18, bool dalSupervisore = false)
        {
            var persona = _db.Dipendenti.Single(d => d.Utente.Cognome == cognome);
            var team = _db.Team.Single(t => t.Nome == teamRichiedente);
            var data = _oggi.AddDays(giorni);
            var turno = _db.AssegnazioniTeam.SingleOrDefault(a => a.BarcaId == _barca.Id && a.Data == data && a.Slot == slot);
            if (turno == null)
                _db.AssegnazioniTeam.Add(new AssegnazioneTeam { BarcaId = _barca.Id, TeamId = team.Id, Data = data, Slot = slot });

            var richiesta = new Richiesta
            {
                DipendenteId = persona.Id, BarcaId = _barca.Id, Data = data, Slot = slot, Ruolo = Ruolo.Operaio,
                TeamRichiedenteId = team.Id, TeamRichiedenteIdStorico = team.Id, TeamRichiedenteNomeStorico = team.Nome,
                RichiedenteId = dalSupervisore ? _db.Utenti.Single(u => u.IsSupervisore).Id
                    : _db.Dipendenti.Single(d => d.Id == team.CapogruppoId).UtenteId,
                DestinatarioId = _db.Dipendenti.Single(d => d.Id == _db.Team.Single(t => t.Id == persona.TeamId).CapogruppoId).UtenteId,
                Stato = StatoRichiesta.InAttesa
            };
            _db.Richieste.Add(richiesta);
            _db.SaveChanges();
            return richiesta;
        }

        private async Task<HttpClient> Collegato(string email)
        {
            var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            using var esito = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email, ["Password"] = DataGenerator.PasswordDiProva
            }));
            Assert.Equal(HttpStatusCode.Redirect, esito.StatusCode);
            return client;
        }

        private static string Antiforgery(string html) =>
            Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        private static async Task<HttpResponseMessage> Invia(HttpClient client, string pagina, string azione, object dati, string token)
        {
            using var richiesta = new HttpRequestMessage(HttpMethod.Post, $"{pagina}/{azione}") { Content = JsonContent.Create(dati) };
            if (token != null)
                richiesta.Headers.Add("RequestVerificationToken", token);
            return await client.SendAsync(richiesta);
        }

        private Richiesta Leggi(Guid id) => _db.Richieste.AsNoTracking().Single(r => r.Id == id);

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Il_supervisore_decide_e_annulla_con_un_gettone_legato_all_utente(bool accetta)
        {
            var richiesta = Prepara("Ricci", "Team 2");
            using var supervisore = await Collegato(Supervisore);
            using var capo = await Collegato(AltroCapogruppo);
            var lista = WebUtility.HtmlDecode(await supervisore.GetStringAsync(PaginaSupervisore));
            Assert.Contains("Elena Ricci", lista);
            Assert.Contains("Barca R8 · Sito R8", lista);
            Assert.Contains("id=\"badgeRichieste\"", lista);
            var token = Antiforgery(lista);
            var azione = accetta ? "Accetta" : "Rifiuta";

            using var senzaToken = await Invia(supervisore, PaginaSupervisore, azione, richiesta.Id, null);
            Assert.Equal(HttpStatusCode.BadRequest, senzaToken.StatusCode);
            using var negata = await capo.GetAsync(PaginaSupervisore);
            Assert.Equal(HttpStatusCode.Redirect, negata.StatusCode);
            using var esito = await Invia(supervisore, PaginaSupervisore, azione, richiesta.Id, token);
            Assert.Equal(HttpStatusCode.OK, esito.StatusCode);
            var gettone = (await esito.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("gettone").GetString();
            var stato = accetta ? StatoRichiesta.Accettata : StatoRichiesta.Rifiutata;
            Assert.Equal(stato, Leggi(richiesta.Id).Stato);
            Assert.Equal(_db.Utenti.Single(u => u.IsSupervisore).Id, Leggi(richiesta.Id).DecisoreId);
            var archivio = WebUtility.HtmlDecode(await supervisore.GetStringAsync($"{PaginaSupervisore}?stato={stato}"));
            Assert.Contains("Mario Rossi, al posto di Luisa Bianchi", archivio);
            Assert.DoesNotContain("data-decisione=", archivio);
            using var undo = await Invia(supervisore, PaginaSupervisore, "Annulla", gettone, token);
            Assert.Equal(HttpStatusCode.OK, undo.StatusCode);
            Assert.Equal(StatoRichiesta.InAttesa, Leggi(richiesta.Id).Stato);
            Assert.DoesNotContain(_db.Avvisi.AsNoTracking(), a => a.DecisioneRichiestaId.HasValue);
            using var riuso = await Invia(supervisore, PaginaSupervisore, "Annulla", gettone, token);
            Assert.Equal(HttpStatusCode.BadRequest, riuso.StatusCode);
        }

        [Fact]
        public async Task Il_supervisore_vede_assenza_e_scadenza_prima_che_la_sidebar_venga_contata()
        {
            var scaduta = Prepara("Ricci", "Team 2", -1);
            Prepara("Ricci", "Team 2");
            var capo = _db.Dipendenti.Single(d => d.Utente.Cognome == "Bianchi");
            _db.Assenze.Add(new Assenza
            {
                DipendenteId = capo.Id, Dal = _oggi, Al = _oggi.AddDays(2), Stato = StatoAssenza.Approvata, Tipo = TipoAssenza.Ferie
            });
            await _db.SaveChangesAsync();

            using var supervisore = await Collegato(Supervisore);
            var pagina = WebUtility.HtmlDecode(await supervisore.GetStringAsync(PaginaSupervisore));
            Assert.Contains("Assente", pagina);
            Assert.Equal(StatoRichiesta.Scaduta, Leggi(scaduta.Id).Stato);
            var badge = Regex.Match(pagina, "id=\"badgeRichieste\"[^>]*>(\\d+)</span>").Groups[1].Value;
            Assert.Equal(_db.Richieste.AsNoTracking().Count(r => r.Stato == StatoRichiesta.InAttesa).ToString(), badge);
            var archivio = await supervisore.GetStringAsync($"{PaginaSupervisore}?stato=Scaduta&giorni=Tutti");
            Assert.Contains("Slot iniziato senza decisione", archivio);
            Assert.Contains("Barca R8", archivio);
            Assert.Single(_db.Avvisi.AsNoTracking().Where(a => a.Tipo == TipoAvvisoInformativo.EsitoRichiesta
                && a.Titolo.StartsWith("Richiesta scaduta") && a.Dettaglio.Contains("Barca R8")));
        }
    }
}
