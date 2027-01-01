using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using JsonSerializer = System.Text.Json.JsonSerializer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Web;
using PortPlanner.Web.Areas.Supervisore;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Tests
{
    public class TeamWebTests
    {
        private const string Pagina = "/Supervisore/Team";
        private const string Supervisore = "mario.rossi@portplanner.it";

        [Fact]
        public async Task Team_mostra_assenza_del_capogruppo_e_icona_dell_anomalia_del_membro()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var team = await db.Team.SingleAsync(t => t.Nome == "Team 2");
            var oggi = Orologio.Oggi;
            db.Assenze.Add(new Assenza
            {
                DipendenteId = team.CapogruppoId!.Value, Tipo = TipoAssenza.Permesso,
                Dal = oggi, Al = oggi.AddDays(1), Stato = StatoAssenza.Approvata
            });
            await db.SaveChangesAsync();

            using var client = await Collegato(app, Supervisore);
            var html = WebUtility.HtmlDecode(await client.GetStringAsync($"{Pagina}?teamId={team.Id}"));
            Assert.Equal(2, Regex.Matches(html, "fa-calendar-xmark me-1\" aria-hidden=\"true\"></i>Assente · Permesso · [^<]+").Count);
            Assert.Contains("text-bg-warning ms-1\"><i class=\"fa-solid fa-triangle-exclamation me-1\" aria-hidden=\"true\"></i>Anomalia", html);
        }

        [Theory]
        [InlineData("valido")]
        [InlineData("altro profilo")]
        public async Task R3_aggiunta_http_verifica_profilo_e_undo(string scenario)
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var team = await db.Team.AsNoTracking().FirstAsync();
            var persona = await db.Dipendenti.AsNoTracking().FirstAsync(d => d.TeamId == null);
            using var supervisore = await Collegato(app, Supervisore);
            var pagina = await supervisore.GetStringAsync($"{Pagina}?teamId={team.Id}");
            Assert.Equal(3, Regex.Matches(pagina, "data-aggiungi-membro=").Count);
            Assert.Contains("data-sposta-membro", pagina);
            Assert.Contains("data-rimuovi-membro", pagina);
            Assert.Contains("data-persona=\"" + persona.Id + "\"", pagina);
            using var capogruppo = scenario == "altro profilo" ? await Collegato(app, "anna.conti@portplanner.it") : null;
            var dati = new Dictionary<string, string>
            {
                ["dipendenteId"] = persona.Id.ToString(), ["destinazioneId"] = team.Id.ToString(),
                ["versioneDestinazione"] = team.Versione.ToString(), ["ruoloSezione"] = persona.RuoloPrincipale.ToString()
            };

            using var risposta = await Invia(capogruppo ?? supervisore, "ModificaAppartenenza", dati);
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            if (scenario == "altro profilo")
                Assert.Contains("/AccessoNegato/Index", risposta.Headers.Location.OriginalString);
            if (scenario == "valido")
            {
                Assert.True(await db.Dipendenti.AnyAsync(d => d.Id == persona.Id && d.TeamId == team.Id));
                var aggiornata = await supervisore.GetStringAsync(risposta.Headers.Location);
                var token = Campo(aggiornata, "data-token");
                using var undo = await InviaUndo(supervisore, token);
                Assert.Equal(HttpStatusCode.Redirect, undo.StatusCode);
            }
            Assert.True(await db.Dipendenti.AnyAsync(d => d.Id == persona.Id && d.TeamId == null));
        }

        [Theory]
        [InlineData("valido")]
        [InlineData("altro supervisore")]
        [InlineData("riutilizzo")]
        [InlineData("scaduto")]
        public async Task Undo_http_con_sessione_e_token_monouso(string scenario)
        {
            var ora = DateTimeOffset.UtcNow;
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica, () => ora);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var primoTeam = await db.Team.OrderBy(t => t.Nome).Select(t => t.Id).FirstAsync();
            var capogruppo = await db.Dipendenti.Where(d => d.TeamId == null).Select(d => d.Id).FirstAsync();
            const string altroSupervisore = "secondo@portplanner.it";
            db.Utenti.Add(new Utente
            {
                Email = altroSupervisore, Nome = "Secondo", Cognome = "Supervisore", IsSupervisore = true,
                PasswordHash = Utente.CalcolaHash(DataGenerator.PasswordDiProva)
            });
            await db.SaveChangesAsync();

            using var client = await Collegato(app, Supervisore);
            using var creazione = await Invia(client, "Edit", new()
            {
                ["nome"] = "AAA Team provvisorio", ["capogruppoId"] = capogruppo.ToString()
            });
            Assert.Equal(HttpStatusCode.Redirect, creazione.StatusCode);
            var pagina = await client.GetStringAsync(creazione.Headers.Location);
            var teamId = await db.Team.Where(t => t.Nome == "AAA Team provvisorio").Select(t => t.Id).SingleAsync();
            var token = Campo(pagina, "data-token");

            if (scenario == "scaduto")
                ora = ora.AddMilliseconds(TeamUndoStore.DurataTokenMillisecondi);

            if (scenario == "altro supervisore")
            {
                using var altro = await Collegato(app, altroSupervisore);
                using var rispostaAltro = await InviaUndo(altro, token);
                Assert.Equal(HttpStatusCode.Redirect, rispostaAltro.StatusCode);
                Assert.Contains("non appartiene", WebUtility.HtmlDecode(await altro.GetStringAsync(rispostaAltro.Headers.Location)));
                Assert.True(await db.Team.AnyAsync(t => t.Id == teamId));
            }

            using var risposta = await InviaUndo(client, token);
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Equal(Pagina, risposta.Headers.Location.OriginalString);
            var finale = WebUtility.HtmlDecode(await client.GetStringAsync(risposta.Headers.Location));
            if (scenario == "scaduto")
            {
                Assert.Contains("scaduto", finale);
                Assert.True(await db.Team.AnyAsync(t => t.Id == teamId));
                return;
            }

            Assert.False(await db.Team.AnyAsync(t => t.Id == teamId));
            Assert.DoesNotContain("AAA Team provvisorio", finale);
            var selezionato = Assert.Single(Regex.Matches(finale, "<a[^>]*aria-current=\"true\"[^>]*>"));
            Assert.Contains(primoTeam.ToString(), selezionato.Value);

            if (scenario == "riutilizzo")
            {
                using var ripetizione = await InviaUndo(client, token);
                Assert.Equal(HttpStatusCode.Redirect, ripetizione.StatusCode);
                var ripetuta = MessaggioToast(await client.GetStringAsync(ripetizione.Headers.Location));
                Assert.Contains("già stato usato", ripetuta);
                Assert.False(await db.Team.AnyAsync(t => t.Id == teamId));
            }
        }

        [Fact]
        public async Task Edit_http_con_id_modifica_il_nome_del_team()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var team = await db.Team.AsNoTracking().SingleAsync(t => t.Nome == "Team 2");
            var numeroTeam = await db.Team.CountAsync();
            using var client = await Collegato(app, Supervisore);

            using var risposta = await Invia(client, "Edit", new()
            {
                ["id"] = team.Id.ToString(), ["nome"] = "Alfa", ["capogruppoId"] = team.CapogruppoId.ToString()
            });

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Contains($"teamId={team.Id}", risposta.Headers.Location.OriginalString);
            Assert.Equal("Alfa", await db.Team.Where(t => t.Id == team.Id).Select(t => t.Nome).SingleAsync());
            Assert.Equal(numeroTeam, await db.Team.CountAsync());
            var pagina = WebUtility.HtmlDecode(await client.GetStringAsync(risposta.Headers.Location));
            Assert.Contains("Alfa aggiornato", pagina);
            Assert.DoesNotContain("Team Alfa aggiornato", pagina);
        }

        [Fact]
        public async Task Edit_http_con_id_malformato_non_crea_un_team()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var capogruppo = await db.Dipendenti.Where(d => d.TeamId == null).Select(d => d.Id).FirstAsync();
            var numeroTeam = await db.Team.CountAsync();
            using var client = await Collegato(app, Supervisore);

            using var risposta = await Invia(client, "Edit", new()
            {
                ["id"] = "non-un-guid", ["nome"] = "Alfa", ["capogruppoId"] = capogruppo.ToString()
            });

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Equal(Pagina, risposta.Headers.Location.OriginalString);
            Assert.Equal(numeroTeam, await db.Team.CountAsync());
            Assert.Contains("non sono validi", MessaggioToast(await client.GetStringAsync(risposta.Headers.Location)));
        }

        [Fact]
        public async Task Edit_http_con_capogruppo_malformato_resta_sul_team()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var team = await db.Team.AsNoTracking().SingleAsync(t => t.Nome == "Team 3");
            using var client = await Collegato(app, Supervisore);

            using var risposta = await Invia(client, "Edit", new()
            {
                ["id"] = team.Id.ToString(), ["nome"] = "Alfa", ["capogruppoId"] = "non-un-guid"
            });

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Contains($"teamId={team.Id}", risposta.Headers.Location.OriginalString);
            Assert.Equal("Team 3", await db.Team.Where(t => t.Id == team.Id).Select(t => t.Nome).SingleAsync());
        }

        [Fact]
        public async Task Anteprima_http_mostra_i_blocchi_e_il_post_ricontrolla_le_richieste()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var teamId = await db.Team.Where(t => t.Nome == "Team 2").Select(t => t.Id).SingleAsync();
            using var client = await Collegato(app, Supervisore);
            var pagina = WebUtility.HtmlDecode(await client.GetStringAsync($"{Pagina}?teamId={teamId}"));
            Assert.Contains("3 richieste future ancora modificabili", pagina);
            Assert.Contains("1 richiesta storica sarà conservata", pagina);
            Assert.Contains("In attesa", pagina);
            Assert.Contains("Accettata", pagina);
            Assert.Contains("Rifiutata", pagina);
            Assert.Contains("6–12", pagina);
            Assert.Matches("<button[^>]+disabled[^>]*>Elimina team</button>", pagina);

            using var risposta = await Invia(client, "Elimina", new()
            {
                ["teamId"] = teamId.ToString()
            });
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.True(await db.Team.AnyAsync(t => t.Id == teamId));
            Assert.Contains("richieste future ancora modificabili",
                WebUtility.HtmlDecode(await client.GetStringAsync(risposta.Headers.Location)));
        }

        [Fact]
        public async Task Undo_post_non_e_accessibile_al_capogruppo_autenticato()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var client = await Collegato(app, "anna.conti@portplanner.it");
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Capogruppo/Team")).StatusCode);

            using var risposta = await InviaUndo(client, "token-non-rilevante");
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Contains("/AccessoNegato/Index", risposta.Headers.Location.OriginalString);
        }

        [Fact]
        public async Task Elimina_rifiuta_una_richiesta_comparsa_dopo_l_anteprima()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var client = await Collegato(app, Supervisore);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var teamId = await db.Team.Where(t => t.Nome == "Team 3").Select(t => t.Id).SingleAsync();
            var anteprima = await client.GetStringAsync($"{Pagina}?teamId={teamId}");
            Assert.DoesNotContain("Eliminazione bloccata", anteprima);

            var lavoratore = await db.Dipendenti.FirstAsync(d => d.TeamId != teamId);
            var supervisore = await db.Utenti.SingleAsync(u => u.IsSupervisore);
            db.Richieste.Add(new Richiesta
            {
                TeamRichiedenteId = teamId, TeamRichiedenteIdStorico = teamId, TeamRichiedenteNomeStorico = "Team 3",
                DipendenteId = lavoratore.Id, BarcaId = (await db.Barche.FirstAsync()).Id,
                Data = Orologio.Oggi.AddDays(1), Slot = Slot.Dalle6Alle12,
                Stato = StatoRichiesta.InAttesa, Ruolo = Ruolo.Operaio,
                RichiedenteId = supervisore.Id, DestinatarioId = supervisore.Id
            });
            await db.SaveChangesAsync();

            using var risposta = await Invia(client, "Elimina", new()
            {
                ["teamId"] = teamId.ToString()
            });
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Contains("richieste future ancora modificabili",
                MessaggioToast(await client.GetStringAsync(risposta.Headers.Location)));
            Assert.True(await db.Team.AnyAsync(t => t.Id == teamId));
        }

        [Fact]
        public async Task Undo_indeterminato_mostra_l_esito_e_consuma_il_token()
        {
            var guasto = new GuastoParzialeUndo();
            var ora = DateTimeOffset.UtcNow;
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica, () => ora, guasto);
            using var client = await Collegato(app, Supervisore);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var team = await db.Team.AsNoTracking().SingleAsync(t => t.Nome == "Team 3");
            guasto.TeamDuplicatoId = await db.Team.Where(t => t.Nome == "Team 2").Select(t => t.Id).SingleAsync();
            var pagina = await client.GetStringAsync($"{Pagina}?teamId={team.Id}");
            using var elimina = await Invia(client, "Elimina", new()
            {
                ["teamId"] = team.Id.ToString()
            });
            Assert.Equal(HttpStatusCode.Redirect, elimina.StatusCode);
            pagina = await client.GetStringAsync(elimina.Headers.Location);
            var token = Campo(pagina, "data-token");

            guasto.Attivo = true;
            using var undo = await InviaUndo(client, token);
            Assert.Equal(HttpStatusCode.Redirect, undo.StatusCode);
            var messaggio = MessaggioToast(await client.GetStringAsync(undo.Headers.Location));
            Assert.Contains("Non è stato possibile verificare l’esito dell’annullamento", messaggio);
            Assert.DoesNotContain("Duplicato", messaggio);
            Assert.True(await db.AssegnazioniTeam.AnyAsync(a => a.TeamId == team.Id));
            Assert.Null(await db.Dipendenti.Where(d => d.Id == team.CapogruppoId).Select(d => d.TeamId).SingleAsync());

            Assert.False(guasto.Attivo);
            using var ripeti = await InviaUndo(client, token);
            Assert.Equal(HttpStatusCode.Redirect, ripeti.StatusCode);
            Assert.Contains("già stato usato", MessaggioToast(await client.GetStringAsync(ripeti.Headers.Location)));
        }

        private sealed class GuastoParzialeUndo : SaveChangesInterceptor
        {
            public bool Attivo { get; set; }
            public Guid TeamDuplicatoId { get; set; }

            public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                if (Attivo)
                {
                    Attivo = false;
                    eventData.Context.Add(new Team { Id = TeamDuplicatoId, Nome = "Duplicato" });
                }
                return ValueTask.FromResult(result);
            }
        }

        [Fact]
        public async Task I_servizi_registrati_nel_web_acquisiscono_lo_stesso_gate()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var scopeTeam = app.Services.CreateScope();
            using var scopePiano = app.Services.CreateScope();
            using var scopeRichieste = app.Services.CreateScope();
            var gate = TeamMutationGate.Shared;
            var db = scopeTeam.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var team = await db.Team.AsNoTracking().FirstAsync();
            var slot = await db.SlotNonLavorativi.AsNoTracking().FirstAsync();
            var richiesta = await db.Richieste.AsNoTracking()
                .Where(r => r.Stato == StatoRichiesta.InAttesa)
                .Select(r => new { r.Id, r.RichiedenteId, r.Data, r.Slot })
                .FirstAsync();
            Task modifica;
            Task pianificazione;
            Task richieste;
            using (await gate.EntraAsync())
            {
                modifica = scopeTeam.ServiceProvider.GetRequiredService<TeamService>().Handle(new ModificaTeamCommand
                    { TeamId = team.Id, CapogruppoId = team.CapogruppoId.Value, Nome = "Modificato" });
                pianificazione = scopePiano.ServiceProvider.GetRequiredService<PianificazioneService>()
                    .Handle(new SbloccaSlotCommand
                    {
                        BarcaId = slot.BarcaId, Data = slot.Data, Oggi = slot.Data, Slot = slot.Slot,
                        TeamAttualeId = await db.AssegnazioniTeam.Where(a => a.BarcaId == slot.BarcaId
                            && a.Data == slot.Data && a.Slot == slot.Slot).Select(a => (Guid?)a.TeamId).SingleOrDefaultAsync()
                    });
                richieste = scopeRichieste.ServiceProvider.GetRequiredService<RichiesteService>()
                    .Handle(new RitiraRichiestaCommand
                    {
                        RichiestaId = richiesta.Id,
                        RichiedenteId = richiesta.RichiedenteId.Value,
                        Istante = RichiesteTempo.InizioSlot(richiesta.Data, richiesta.Slot).AddMinutes(-1)
                    });
                Assert.False(modifica.IsCompleted);
                Assert.False(pianificazione.IsCompleted);
                Assert.False(richieste.IsCompleted);
            }
            await Task.WhenAll(modifica, pianificazione, richieste).WaitAsync(TimeSpan.FromSeconds(10));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Controller_dopo_undo_creazione_seleziona_il_primo_team_o_mostra_il_vuoto(bool conAltriTeam)
        {
            await using var db = ContestoDiTest.Vuoto();
            var capogruppo = new Dipendente { Utente = new Utente { Nome = "Uno", Cognome = "Demo" } };
            var altro = new Dipendente { Utente = new Utente { Nome = "Due", Cognome = "Demo" } };
            db.Dipendenti.AddRange(capogruppo, altro);
            await db.SaveChangesAsync();
            var servizio = ServiziDiTest.Team(db);
            var comando = new CreaTeamCommand { Nome = "A", CapogruppoId = capogruppo.Id };
            var creato = await servizio.Handle(comando);
            var atteso = conAltriTeam
                ? (await servizio.Handle(new CreaTeamCommand { Nome = "B", CapogruppoId = altro.Id })).Id : (Guid?)null;

            var store = new TeamUndoStore();
            var utenteId = Guid.NewGuid();
            Assert.True(store.ProvaRegistra(utenteId, comando.Ripristino, out var token));
            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, utenteId.ToString()) }))
            };
            var controller = new TeamController(servizio, store, NullLogger<TeamController>.Instance)
            {
                ControllerContext = new ControllerContext { HttpContext = http },
                TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(http,
                    new TempDataVuoti())
            };

            var redirect = Assert.IsType<RedirectToRouteResult>(await controller.Annulla(token));
            Assert.Equal("Index", redirect.RouteValues["action"]);
            Assert.Equal("Team", redirect.RouteValues["controller"]);
            Assert.Equal("Supervisore", redirect.RouteValues["area"]);
            Assert.False(redirect.RouteValues.ContainsKey("teamId"));
            var model = Assert.IsType<TeamIndexViewModel>(Assert.IsType<ViewResult>(await controller.Index(creato.Id)).Model);
            Assert.Equal(atteso, model.TeamSelezionatoId);
            Assert.Equal(conAltriTeam, model.TeamSelezionato != null);
        }

        [Fact]
        public async Task Pagina_team_mostra_badge_assente_quando_capogruppo_ha_assenza_approvata_oggi()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var team = await db.Team.Include(t => t.Capogruppo).SingleAsync(t => t.Nome == "Team 2");
            var oggi = Orologio.Oggi;
            db.Assenze.Add(new Assenza
            {
                DipendenteId = team.CapogruppoId.Value,
                Tipo = TipoAssenza.Malattia,
                Stato = StatoAssenza.Approvata,
                Dal = oggi,
                Al = oggi.AddDays(1)
            });
            await db.SaveChangesAsync();

            using var client = await Collegato(app, Supervisore);
            var pagina = WebUtility.HtmlDecode(await client.GetStringAsync($"{Pagina}?teamId={team.Id}"));
            Assert.Contains("Assente", pagina);
            Assert.Contains("Malattia", pagina);
        }

        [Fact]
        public async Task Team_archiviato_sparisce_da_gestione_team_e_resta_sola_lettura_nello_storico_2_0_e_2_1()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = AppIsolata(fabbrica);
            Guid teamId;
            Guid barcaId;
            DateOnly dataPassata;
            Slot slotPassato;
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var team = await db.Team.SingleAsync(t => t.Nome == "Team 3");
                teamId = team.Id;
                var oggi = Orologio.Oggi;
                barcaId = await db.Barche.Where(b => b.Nome == "Barca B").Select(b => b.Id).SingleAsync();
                dataPassata = oggi;
                slotPassato = Slot.Dalle0Alle6;
                var dipendente = await db.Dipendenti.FirstAsync(d => d.TeamId == teamId);
                // Garantisce un turno nello slot 0-6 di oggi (già iniziato o reso tale rispetto a un istante esplicito).
                if (!await db.AssegnazioniTeam.AnyAsync(a => a.BarcaId == barcaId && a.Data == dataPassata && a.Slot == slotPassato))
                {
                    db.AssegnazioniTeam.Add(new AssegnazioneTeam
                    {
                        BarcaId = barcaId, Data = dataPassata, Slot = slotPassato, TeamId = teamId,
                        Persone = { new AssegnazionePersona { DipendenteId = dipendente.Id, Ruolo = dipendente.RuoloPrincipale } }
                    });
                    await db.SaveChangesAsync();
                }

                // Archivia con un istante successivo all'inizio dello slot 0-6 di oggi così il turno resta nello storico.
                var servizio = scope.ServiceProvider.GetRequiredService<TeamService>();
                await servizio.Handle(new EliminaTeamCommand
                {
                    TeamId = teamId,
                    Istante = RichiesteTempo.InizioSlot(dataPassata, slotPassato).AddMinutes(1)
                });
            }

            using var client = await Collegato(app, Supervisore);
            var paginaTeam = WebUtility.HtmlDecode(await client.GetStringAsync(Pagina));
            Assert.DoesNotContain($"teamId={teamId}", paginaTeam);

            var pagina20 = WebUtility.HtmlDecode(await client.GetStringAsync($"/Supervisore/DettaglioGiorno?barcaId={barcaId}&data={dataPassata:yyyy-MM-dd}"));
            Assert.Contains("Team 3", pagina20);
            Assert.Contains("Archiviato", pagina20);

            var pagina21 = WebUtility.HtmlDecode(await client.GetStringAsync($"/Supervisore/GestioneSlot?barcaId={barcaId}&data={dataPassata:yyyy-MM-dd}&slot={slotPassato}"));
            Assert.Contains("Team 3", pagina21);
            Assert.Contains("Team archiviato: sola lettura.", pagina21);
            Assert.DoesNotContain("Richiedi dipendenti da altri team", pagina21);
        }

        private sealed class TempDataVuoti : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider
        {
            public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
            public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
        }

        private static WebApplicationFactory<Program> AppIsolata(
            WebApplicationFactory<Program> fabbrica, Func<DateTimeOffset> ora = null, SaveChangesInterceptor interceptor = null)
        {
            var options = interceptor == null ? ContestoDiTest.Opzioni() : ContestoDiTest.Opzioni(interceptor);
            return fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(options);
                if (ora != null)
                {
                    services.RemoveAll<TeamUndoStore>();
                    services.AddSingleton(new TeamUndoStore(ora));
                }
            }));
        }

        private static async Task<HttpClient> Collegato(WebApplicationFactory<Program> app, string email)
        {
            var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            using var risposta = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email, ["Password"] = DataGenerator.PasswordDiProva
            }));
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            return client;
        }

        private static string MessaggioToast(string pagina)
        {
            var valore = Regex.Match(pagina, """escapeMarkup:true,text:("(?:\\.|[^"\\])*"),duration:""");
            Assert.True(valore.Success, "Toast di esito assente.");
            return JsonSerializer.Deserialize<string>(valore.Groups[1].Value);
        }

        private static string Campo(string pagina, string nome)
        {
            var pattern = nome == "data-token" ? "data-token=\"([^\"]+)\""
                : "name=\"" + nome + "\"[^>]*value=\"([^\"]+)\"";
            var valore = Regex.Match(pagina, pattern);
            Assert.True(valore.Success, "Campo assente: " + nome);
            return WebUtility.HtmlDecode(valore.Groups[1].Value);
        }

        private static Task<HttpResponseMessage> Invia(HttpClient client, string azione, Dictionary<string, string> campi) =>
            client.PostAsync(Pagina + "/" + azione, new FormUrlEncodedContent(campi));

        private static Task<HttpResponseMessage> InviaUndo(HttpClient client, string token) =>
            Invia(client, "Annulla", new Dictionary<string, string> { ["token"] = token });
    }
}
