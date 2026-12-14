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
using PortPlanner.Services.Richieste;
using PortPlanner.Web;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    // "Richiedi dipendenti da altri team" del capogruppo, sullo slot del Team 2 fra due giorni.
    public sealed class RichiediDipendentiTests : IDisposable
    {
        private const string Pagina = "/Capogruppo/GestioneSlot";

        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;
        private readonly IServiceScope _scope;
        private readonly PortPlannerDbContext _db;

        // Un database tutto suo: due app avviate insieme su quello predefinito possono seminarlo due volte.
        public RichiediDipendentiTests()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            _app = _fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(options);
                services.RemoveAll<AnnullaSlotStore>();
                services.AddSingleton(new AnnullaSlotStore(() => new DateTimeOffset(2026, 11, 17, 9, 0, 0, TimeSpan.Zero)));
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

        private async Task<AssegnazioneTeam> Turno()
        {
            var data = Orologio.Oggi.AddDays(2);
            return await _db.AssegnazioniTeam.AsNoTracking()
                .SingleAsync(a => a.Barca.Nome == "Barca A" && a.Data == data && a.Slot == Slot.Dalle12Alle18);
        }

        private async Task<Dipendente> Persona(string cognome) =>
            await _db.Dipendenti.Include(d => d.Utente).SingleAsync(d => d.Utente.Cognome == cognome);

        private static string Gettone(string html) =>
            Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

        private async Task<(HttpClient Client, string Antiforgery)> Collegato(string email = "anna.conti@portplanner.it")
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
            return (client, Gettone(await client.GetStringAsync("/Capogruppo/Home")));
        }

        private static async Task<HttpResponseMessage> Invia((HttpClient Client, string Antiforgery) chi, string azione, object corpo)
        {
            using var richiesta = new HttpRequestMessage(HttpMethod.Post, $"{Pagina}/{azione}") { Content = JsonContent.Create(corpo) };
            richiesta.Headers.Add("RequestVerificationToken", chi.Antiforgery);
            return await chi.Client.SendAsync(richiesta);
        }

        private static object Richiesta(AssegnazioneTeam turno, Guid dipendenteId, Ruolo ruolo = Ruolo.Operaio) => new
        {
            barcaId = turno.BarcaId,
            data = turno.Data.ToString("yyyy-MM-dd"),
            slot = (int)turno.Slot,
            dipendenteId,
            ruolo = (int)ruolo
        };

        private static async Task<JsonElement> Corpo(HttpResponseMessage risposta) =>
            await risposta.Content.ReadFromJsonAsync<JsonElement>();

        private Task<List<Richiesta>> Richieste(Guid dipendenteId) =>
            _db.Richieste.AsNoTracking().Where(r => r.DipendenteId == dipendenteId).ToListAsync();

        // La voce del pannello di una persona.
        private async Task<string> Voce(AssegnazioneTeam turno, Dipendente persona, Ruolo ruolo = Ruolo.Operaio)
        {
            var (client, _) = await Collegato();
            var pannello = WebUtility.HtmlDecode(await client.GetStringAsync(
                $"{Pagina}/Candidati?barcaId={turno.BarcaId}&data={turno.Data:yyyy-MM-dd}&slot={turno.Slot}&ruolo={ruolo}&altriTeam=true"));
            var voce = pannello[pannello.IndexOf($"data-nome=\"{persona.Utente.NomeCompleto}\"")..];
            return voce[..voce.IndexOf("</li>")];
        }

        [Fact]
        public async Task Il_pannello_non_mostra_i_membri_del_team_ne_i_dati_riservati()
        {
            var turno = await Turno();
            var (client, _) = await Collegato();

            var pannello = WebUtility.HtmlDecode(await client.GetStringAsync(
                $"{Pagina}/Candidati?barcaId={turno.BarcaId}&data={turno.Data:yyyy-MM-dd}&slot={turno.Slot}&ruolo=Operaio&altriTeam=true"));

            Assert.Contains("Davide Longo", pannello);
            Assert.Contains("Al supervisore", pannello);
            Assert.DoesNotContain("Sara Fontana", pannello);
            Assert.DoesNotContain("Mancano", pannello);
            Assert.DoesNotContain("Preferisce", pannello);
            Assert.DoesNotContain("ferie", pannello);
            Assert.DoesNotContain("malattia", pannello);
            Assert.DoesNotContain("Contratto", pannello);
            Assert.DoesNotContain("di lavoro consecutive", pannello);
        }

        [Fact]
        public async Task La_richiesta_va_al_capogruppo_e_l_annulla_la_ritira_una_volta()
        {
            var turno = await Turno();
            var longo = await Persona("Longo");
            var anna = await Collegato();

            using var inviata = await Invia(anna, "Richiedi", Richiesta(turno, longo.Id));
            Assert.Equal(HttpStatusCode.OK, inviata.StatusCode);
            var esito = await Corpo(inviata);
            Assert.Equal("Team 1", esito.GetProperty("teamDestinatario").GetString());
            Assert.Equal(StatoRichiesta.InAttesa, (await Richieste(longo.Id)).Single(r => r.Data == turno.Data && r.Slot == turno.Slot).Stato);
            var voce = await Voce(turno, longo);
            Assert.Contains("Inviata", voce);
            Assert.DoesNotContain("data-scegli", voce);

            using var doppia = await Invia(anna, "Richiedi", Richiesta(turno, longo.Id));
            Assert.Equal(HttpStatusCode.BadRequest, doppia.StatusCode);

            var annullo = new { gettone = esito.GetProperty("gettone").GetString() };
            using var ritirata = await Invia(anna, "Annulla", annullo);
            Assert.Equal(HttpStatusCode.OK, ritirata.StatusCode);
            Assert.Equal(StatoRichiesta.Ritirata, (await Richieste(longo.Id)).Single(r => r.Data == turno.Data && r.Slot == turno.Slot).Stato);

            using var ancora = await Invia(anna, "Annulla", annullo);
            Assert.Equal(HttpStatusCode.BadRequest, ancora.StatusCode);
        }

        [Fact]
        public async Task Per_chi_e_senza_team_la_richiesta_va_al_supervisore()
        {
            var turno = await Turno();
            var pini = await Persona("Pini");

            using var risposta = await Invia(await Collegato(), "Richiedi", Richiesta(turno, pini.Id));

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            Assert.Equal(JsonValueKind.Null, (await Corpo(risposta)).GetProperty("teamDestinatario").ValueKind);
            var supervisore = await _db.Utenti.Where(u => u.IsSupervisore).Select(u => u.Id).SingleAsync();
            Assert.Equal(supervisore, (await Richieste(pini.Id)).Single(r => r.Data == turno.Data && r.Slot == turno.Slot).DestinatarioId);
        }

        [Theory]
        [InlineData("membro del team", "Questa persona non si può richiedere")]
        [InlineData("contratto scaduto", "non richiedibile in questa data")]
        [InlineData("fuori competenza", "non è tra le sue competenze")]
        [InlineData("occupato altrove", "non libero")]
        public async Task Chi_non_si_puo_richiedere_viene_respinto_con_un_messaggio(string caso, string messaggio)
        {
            var turno = await Turno();
            var persona = await Persona(caso == "membro del team" ? "Fontana" : "Longo");
            var ruolo = caso == "fuori competenza" ? Ruolo.Gruista : Ruolo.Operaio;
            if (caso == "contratto scaduto")
                persona.DataFineContratto = Orologio.Oggi.AddDays(-1);
            if (caso == "occupato altrove")
            {
                var barca = await _db.Barche.SingleAsync(b => b.Nome == "Barca B");
                var altro = new AssegnazioneTeam
                {
                    BarcaId = barca.Id,
                    Data = turno.Data,
                    Slot = turno.Slot,
                    TeamId = persona.TeamId.Value,
                    Persone = new List<AssegnazionePersona> { new AssegnazionePersona { DipendenteId = persona.Id, Ruolo = Ruolo.Operaio } }
                };
                _db.AssegnazioniTeam.Add(altro);
            }
            await _db.SaveChangesAsync();

            using var risposta = await Invia(await Collegato(), "Richiedi", Richiesta(turno, persona.Id, ruolo));

            Assert.Equal(HttpStatusCode.BadRequest, risposta.StatusCode);
            var errore = (await Corpo(risposta)).GetProperty("errore").GetString();
            Assert.Contains(messaggio, errore);
            Assert.DoesNotContain("ontratto", errore);
            Assert.Empty((await Richieste(persona.Id)).Where(r => r.Data == turno.Data && r.Slot == turno.Slot));
        }

        [Fact]
        public async Task Si_vedono_le_richieste_di_altri_team_e_i_rifiuti_precedenti()
        {
            var turno = await Turno();
            var longo = await Persona("Longo");
            var team3 = await _db.Team.Include(t => t.Capogruppo).SingleAsync(t => t.Nome == "Team 3");
            Richiesta Precedente(Guid teamId, string teamNome, StatoRichiesta stato) => new()
            {
                DipendenteId = longo.Id,
                BarcaId = turno.BarcaId,
                Data = turno.Data,
                Slot = turno.Slot,
                Ruolo = Ruolo.Operaio,
                TeamRichiedenteId = teamId,
                TeamRichiedenteIdStorico = teamId,
                TeamRichiedenteNomeStorico = teamNome,
                RichiedenteId = team3.Capogruppo.UtenteId,
                DestinatarioId = team3.Capogruppo.UtenteId,
                Stato = stato
            };
            _db.Richieste.Add(Precedente(team3.Id, team3.Nome, StatoRichiesta.InAttesa));
            _db.Richieste.Add(Precedente(turno.TeamId, "Team 2", StatoRichiesta.Rifiutata));
            await _db.SaveChangesAsync();

            var voce = await Voce(turno, longo);

            Assert.Contains("Anche un altro team", voce);
            Assert.DoesNotContain("Team 3", voce);
            Assert.Contains("Richiesta precedente rifiutata", voce);
            Assert.Contains("data-scegli", voce);
        }

        [Fact]
        public async Task Su_uno_slot_gia_iniziato_non_si_richiede()
        {
            var turno = await Turno();
            var longo = await Persona("Longo");
            var anna = (await Persona("Conti")).UtenteId;
            var pianificazione = _scope.ServiceProvider.GetRequiredService<PianificazioneService>();

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => pianificazione.Handle(new RichiediDipendenteCommand
            {
                BarcaId = turno.BarcaId,
                Data = turno.Data,
                Slot = turno.Slot,
                TeamAttualeId = turno.TeamId,
                Oggi = turno.Data,
                Istante = RichiesteTempo.InizioSlot(turno.Data, turno.Slot),
                DipendenteId = longo.Id,
                Ruolo = Ruolo.Operaio,
                RichiedenteId = anna
            }));

            Assert.Contains("già iniziato", errore.Message);
        }

        [Fact]
        public async Task Un_altro_capogruppo_non_richiede_per_questo_slot()
        {
            var turno = await Turno();
            var email = await _db.Team.Where(t => t.Nome == "Team 3").Select(t => t.Capogruppo.Utente.Email).SingleAsync();
            var longo = await Persona("Longo");

            using var risposta = await Invia(await Collegato(email), "Richiedi", Richiesta(turno, longo.Id));

            Assert.Equal(HttpStatusCode.BadRequest, risposta.StatusCode);
            Assert.Empty((await Richieste(longo.Id)).Where(r => r.Data == turno.Data && r.Slot == turno.Slot));
        }
    }
}
