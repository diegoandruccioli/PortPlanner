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
    public sealed class LiveSitoWebTests : IDisposable
    {
        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;
        private readonly IServiceScope _scope;
        private readonly PortPlannerDbContext _db;
        private readonly DateOnly _oggi = Orologio.Oggi;

        public LiveSitoWebTests()
        {
            var opzioni = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
            _app = _fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(opzioni);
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

        private async Task<HttpClient> Collegato(string area)
        {
            var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            using var risposta = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = area == "Supervisore" ? "mario.rossi@portplanner.it" : "anna.conti@portplanner.it",
                ["Password"] = DataGenerator.PasswordDiProva
            }));
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            return client;
        }

        private void AssegnaGiornata(Barca barca, bool ilTuoTeam)
        {
            var team = _db.Team.Single(t => t.Nome == (ilTuoTeam ? "Team 2" : "Team 1"));
            foreach (var fascia in Enum.GetValues<Slot>())
            {
                var turno = _db.AssegnazioniTeam.Include(a => a.Persone)
                    .SingleOrDefault(a => a.BarcaId == barca.Id && a.Data == _oggi && a.Slot == fascia);
                if (turno == null)
                {
                    turno = new AssegnazioneTeam { BarcaId = barca.Id, Data = _oggi, Slot = fascia };
                    _db.AssegnazioniTeam.Add(turno);
                }

                _db.AssegnazioniPersone.RemoveRange(turno.Persone);
                turno.TeamId = team.Id;
                var nomi = ilTuoTeam ? new[] { "Conti", "Neri", "Fontana" } : new[] { "Fiore", "Ricci", "Longo" };
                foreach (var (cognome, ruolo) in nomi.Zip(Enum.GetValues<Ruolo>()))
                    turno.Persone.Add(new AssegnazionePersona
                    {
                        DipendenteId = _db.Dipendenti.Single(d => d.Utente.Cognome == cognome).Id, Ruolo = ruolo
                    });
            }
            _db.SaveChanges();
        }

        private static async Task<string> Modal(HttpClient client, string area, Guid sito, string altriParametri = "")
        {
            var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/{area}/LiveSito?sitoId={sito}{altriParametri}"));
            Assert.Contains("id=\"home\" v-cloak", html);
            Assert.Contains("id=\"Seed_JSON\"", html);
            Assert.Contains("HomeAggiornata: modello.ricarica", html);
            Assert.Contains("/js/componenti/pp-live-sito.js", html);
            var modal = Regex.Match(html, "<div id=\"liveSito\".*?(?=</main>)", RegexOptions.Singleline).Value;
            Assert.NotEmpty(modal);
            Assert.Contains($"aria-label=\"Chiudi Live sito\" href=\"/{area}\"", modal);
            Assert.DoesNotContain("<button", modal);
            Assert.DoesNotContain("/GestioneSlot", modal);
            Assert.DoesNotContain("/DettaglioGiorno", modal);
            return modal;
        }

        [Fact]
        public async Task Il_supervisore_vede_barca_turno_ruoli_e_anomalie_in_sola_lettura_sopra_la_home()
        {
            var barca = _db.Barche.Single(b => b.Nome == "Barca A");
            AssegnaGiornata(barca, ilTuoTeam: true);
            using var client = await Collegato("Supervisore");
            var modal = await Modal(client, "Supervisore", barca.SitoId);

            Assert.Contains("Sito 1 · Barca A", modal);
            Assert.Matches(@"Slot (0 – 6|6 – 12|12 – 18|18 – 24)", modal);
            Assert.Matches(@"adesso \d{2}:\d{2}", modal);
            Assert.Contains("Team 2", modal);
            Assert.Contains("Capogruppo Anna Conti", modal);
            Assert.Contains("membri", modal);
            Assert.Contains("Gruisti", modal);
            Assert.Contains("Mulettisti", modal);
            Assert.Contains("Operai", modal);
            Assert.Contains("Sara Fontana", modal);
            Assert.Contains("Anomalia", modal);
            Assert.Contains("Patente muletto scaduta", modal);
            Assert.DoesNotContain("Il tuo team", modal);
            Assert.DoesNotContain("Pianifica la barca", modal);
        }

        [Fact]
        public async Task Il_supervisore_vede_lo_slot_non_lavorativo_vuoto_e_il_prossimo_turno()
        {
            var barca = _db.Barche.Single(b => b.Nome == "Barca A");
            _db.AssegnazioniTeam.RemoveRange(_db.AssegnazioniTeam.Where(a => a.BarcaId == barca.Id && a.Data == _oggi));
            var bloccati = _db.SlotNonLavorativi.Where(s => s.BarcaId == barca.Id && s.Data == _oggi).Select(s => s.Slot).ToList();
            foreach (var fascia in Enum.GetValues<Slot>().Except(bloccati))
                _db.SlotNonLavorativi.Add(new SlotNonLavorativo { BarcaId = barca.Id, Data = _oggi, Slot = fascia });
            _db.SaveChanges();
            using var client = await Collegato("Supervisore");
            var modal = await Modal(client, "Supervisore", barca.SitoId);

            Assert.Contains("Slot non lavorativo", modal);
            Assert.Contains("Nessun team assegnato in questo slot", modal);
            Assert.Contains("Prossimo:", modal);
            Assert.Contains("Team 1", modal);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(false, false)]
        public async Task Il_tag_dipende_dal_turno_e_il_link_dal_team_gestore(bool ilTuoTeam, bool gestita)
        {
            var barca = _db.Barche.Single(b => b.Nome == "Barca A");
            AssegnaGiornata(barca, ilTuoTeam);
            var teamDiAnna = _db.Team.Single(t => t.Nome == "Team 2").Id;
            var altroTeam = _db.Team.Single(t => t.Nome == "Team 1").Id;
            _db.GestioniBarche.Single(g => g.BarcaId == barca.Id).TeamGestoreId = gestita ? teamDiAnna : altroTeam;
            _db.SaveChanges();

            using var client = await Collegato("Capogruppo");
            var modal = await Modal(client, "Capogruppo", barca.SitoId, $"&teamId={altroTeam}");
            Assert.Equal(ilTuoTeam, modal.Contains("Il tuo team"));
            Assert.Equal(gestita, modal.Contains("Pianifica la barca"));
            Assert.Equal(gestita, modal.Contains($"/Capogruppo/GestioneBarca?barcaId={barca.Id}"));
        }

        [Theory]
        [InlineData("Supervisore")]
        [InlineData("Capogruppo")]
        public async Task La_card_del_sito_libero_apre_la_live_e_un_sito_sconosciuto_restituisce_404(string area)
        {
            using var client = await Collegato(area);
            var libero = _db.Siti.Single(s => s.Ordine == 3).Id;
            var home = await client.GetStringAsync($"/{area}/Home");
            Assert.Contains($"/{area}/LiveSito?sitoId={libero}", home);

            var modal = await Modal(client, area, libero);
            Assert.Contains("Sito libero", modal);
            Assert.DoesNotContain("Barca", modal);
            Assert.DoesNotContain("Pianifica la barca", modal);
            Assert.DoesNotContain("Prossimo:", modal);
            using var assente = await client.GetAsync($"/{area}/LiveSito?sitoId={Guid.NewGuid()}");
            Assert.Equal(HttpStatusCode.NotFound, assente.StatusCode);
        }
    }
}
