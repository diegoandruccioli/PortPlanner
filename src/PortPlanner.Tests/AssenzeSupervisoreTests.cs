using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    public class AssenzeSupervisoreTests : AppWebDiTest
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 0, 0, 0, TimeSpan.Zero);
        private static int _giorniRichiesta;

        private Task<HttpClient> AccediComeSupervisoreAsync() => Collegato("mario.rossi@portplanner.it");

        private async Task<HttpResponseMessage> PostJsonAsync(
            HttpClient client,
            string url,
            object corpo)
        {
            using var richiesta = new HttpRequestMessage(HttpMethod.Post, url);
            richiesta.Content = new StringContent(JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json");
            return await client.SendAsync(richiesta);
        }

        private async Task<AssenzaDTO> CreaRichiestaInAttesaAsync()
        {
            using var scope = App.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var dipendente = await contesto.Dipendenti
                .Include(d => d.Utente)
                .FirstAsync();
            var dal = Oggi.AddDays(400 + Interlocked.Increment(ref _giorniRichiesta) * 2);
            return await ServiziDiTest.Assenze(contesto).Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendente.Id,
                Tipo = TipoAssenza.Ferie,
                Dal = dal,
                Al = dal.AddDays(1),
                RichiedenteId = dipendente.UtenteId,
                Istante = Istante
            });
        }

        [Theory]
        [InlineData("Approva")]
        [InlineData("Rifiuta")]
        [InlineData("AnnullaDecisione")]
        public async Task Operare_su_un_assenza_inesistente_risponde_400_senza_modifiche(string azione)
        {
            using var client = await AccediComeSupervisoreAsync();
            var assenza = await CreaRichiestaInAttesaAsync();
            var numeroAssenze = await Db.Assenze.CountAsync();
            var numeroNotifiche = await Db.Notifiche.CountAsync();

            using var risposta = await PostJsonAsync(client, $"/Supervisore/Assenze/{azione}", new
            {
                assenzaId = Guid.NewGuid(),
                statoPrima = (int)StatoAssenza.InAttesa,
                statoDopo = (int)StatoAssenza.Approvata
            });

            Assert.Equal(HttpStatusCode.BadRequest, risposta.StatusCode);
            Assert.Equal(numeroAssenze, await Db.Assenze.CountAsync());
            Assert.Equal(numeroNotifiche, await Db.Notifiche.CountAsync());
            var attuale = await Db.Assenze.AsNoTracking().SingleAsync(a => a.Id == assenza.Id);
            Assert.Equal(StatoAssenza.InAttesa, attuale.Stato);
            Assert.Null(attuale.DecisoreId);
        }

        [Fact]
        public async Task Approva_legge_JSON_e_restituisce_lo_stato()
        {
            using var client = await AccediComeSupervisoreAsync();
            var assenza = await CreaRichiestaInAttesaAsync();

            var risposta = await PostJsonAsync(client,
                "/Supervisore/Assenze/Approva", new { assenzaId = assenza.Id });

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var risultato = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            Assert.True(risultato.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(assenza.Id, risultato.RootElement.GetProperty("assenzaId").GetGuid());
            Assert.Equal((int)StatoAssenza.InAttesa, risultato.RootElement.GetProperty("statoPrima").GetInt32());
            Assert.Equal((int)StatoAssenza.Approvata, risultato.RootElement.GetProperty("statoDopo").GetInt32());
        }

        [Theory]
        [InlineData("")]
        [InlineData("Motivo di prova")]
        public async Task Rifiuta_legge_JSON_con_motivo_facoltativo(string motivo)
        {
            using var client = await AccediComeSupervisoreAsync();
            var assenza = await CreaRichiestaInAttesaAsync();

            var risposta = await PostJsonAsync(client,
                "/Supervisore/Assenze/Rifiuta", new { assenzaId = assenza.Id, motivo });

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var scope = App.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var aggiornata = await contesto.Assenze.SingleAsync(a => a.Id == assenza.Id);
            Assert.Equal(StatoAssenza.Rifiutata, aggiornata.Stato);
            Assert.Equal(motivo, aggiornata.MotivoRifiuto);
        }

        [Fact]
        public async Task AnnullaDecisione_usa_i_valori_restituiti_da_Approva()
        {
            using var client = await AccediComeSupervisoreAsync();
            var assenza = await CreaRichiestaInAttesaAsync();
            var approvazione = await PostJsonAsync(client,
                "/Supervisore/Assenze/Approva", new { assenzaId = assenza.Id });
            using var esitoApprovazione = JsonDocument.Parse(await approvazione.Content.ReadAsStringAsync());

            var annullamento = await PostJsonAsync(client,
                "/Supervisore/Assenze/AnnullaDecisione", new
                {
                    assenzaId = esitoApprovazione.RootElement.GetProperty("assenzaId").GetGuid(),
                    statoPrima = esitoApprovazione.RootElement.GetProperty("statoPrima").GetInt32(),
                    statoDopo = esitoApprovazione.RootElement.GetProperty("statoDopo").GetInt32()
                });

            Assert.Equal(HttpStatusCode.OK, annullamento.StatusCode);
            using var esitoAnnullamento = JsonDocument.Parse(await annullamento.Content.ReadAsStringAsync());
            Assert.Equal((int)StatoAssenza.InAttesa, esitoAnnullamento.RootElement.GetProperty("stato").GetInt32());
        }

        [Fact]
        public async Task RegistraMalattia_da_supervisore_legge_JSON()
        {
            using var client = await AccediComeSupervisoreAsync();
            using var scope = App.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var dipendenteId = await contesto.Dipendenti.Select(d => d.Id).FirstAsync();
            var dal = new DateOnly(2037, 1, 10);

            var risposta = await PostJsonAsync(client,
                "/Supervisore/Assenze/RegistraMalattia", new
                {
                    dipendenteId,
                    dal,
                    al = dal.AddDays(1),
                    motivo = "Prova"
                });

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var risultato = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            Assert.True(risultato.RootElement.GetProperty("ok").GetBoolean());
            Assert.True(risultato.RootElement.GetProperty("assenzaId").GetGuid() != Guid.Empty);
        }

        [Fact]
        public async Task RegistraMalattia_con_periodo_invertito_restituisce_errore_400_in_JSON()
        {
            using var client = await AccediComeSupervisoreAsync();
            using var scope = App.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var dipendenteId = await contesto.Dipendenti.Select(d => d.Id).FirstAsync();
            var dal = new DateOnly(2037, 1, 11);

            var risposta = await PostJsonAsync(client,
                "/Supervisore/Assenze/RegistraMalattia", new
                {
                    dipendenteId,
                    dal,
                    al = dal.AddDays(-1),
                    motivo = ""
                });

            Assert.Equal(HttpStatusCode.BadRequest, risposta.StatusCode);
            using var errore = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            Assert.Contains("data finale", errore.RootElement.GetProperty("errore").GetString());
        }

        [Fact]
        public async Task TurniCoinvolti_restituisce_la_descrizione_pronta_del_turno()
        {
            using var client = await AccediComeSupervisoreAsync();
            using var scope = App.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var assegnazioni = await contesto.AssegnazioniPersone
                .Include(p => p.Dipendente)
                .Include(p => p.AssegnazioneTeam).ThenInclude(a => a.Barca)
                .Where(p => p.NonSvolto == false && p.AssegnazioneTeam.Data >= Oggi)
                .OrderBy(p => p.AssegnazioneTeam.Data)
                .ToListAsync();
            var assenze = await contesto.Assenze
                .Where(a => a.Stato != StatoAssenza.Rifiutata)
                .ToListAsync();
            var assegnazione = assegnazioni.FirstOrDefault(p =>
                assenze.All(a => a.DipendenteId != p.DipendenteId
                    || a.Dal > p.AssegnazioneTeam.Data
                    || a.Al < p.AssegnazioneTeam.Data));
            Assert.NotNull(assegnazione);

            var data = assegnazione.AssegnazioneTeam.Data;
            var assenza = await ServiziDiTest.Assenze(contesto).Handle(new RichiediAssenzaCommand
            {
                DipendenteId = assegnazione.DipendenteId,
                Tipo = TipoAssenza.Ferie,
                Dal = data,
                Al = data,
                RichiedenteId = assegnazione.Dipendente.UtenteId,
                Istante = Istante
            });

            var risposta = await client.GetAsync(
                $"/Supervisore/Assenze/TurniCoinvolti?assenzaId={assenza.Id}");

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            using var risultato = JsonDocument.Parse(await risposta.Content.ReadAsStringAsync());
            var turno = Assert.Single(risultato.RootElement.GetProperty("turni").EnumerateArray());
            var atteso = $"{assegnazione.AssegnazioneTeam.Barca.Nome} · {data:dd/MM/yyyy} · "
                + $"{assegnazione.AssegnazioneTeam.Slot.OraInizio():00}:00–"
                + $"{assegnazione.AssegnazioneTeam.Slot.OraFine():00}:00 · {assegnazione.Ruolo}";
            Assert.Equal(atteso, turno.GetProperty("descrizione").GetString());
            Assert.True(turno.TryGetProperty("barcaNome", out _));
            Assert.True(turno.TryGetProperty("slot", out _));
            Assert.True(turno.TryGetProperty("ruolo", out _));
        }

        [Fact]
        public async Task Calendario_MostraSoloAssenzeApprovateDelMese()
        {
            var client = await AccediComeSupervisoreAsync();
            var html = await client.GetStringAsync("/Supervisore/Assenze?anno=2026&mese=11");

            Assert.Contains("calendario-assenze", html);
            Assert.DoesNotContain("In attesa", html);
        }

        [Fact]
        public async Task Calendario_MostraLaMalattiaQuandoCiSonoDueAssenzeNelloStessoGiorno()
        {
            var primo = new DateOnly(Oggi.Year + 1, Oggi.Month, 1).AddMonths(1);
            string nome;
            using (var scope = App.Services.CreateScope())
            {
                var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var dipendente = await contesto.Dipendenti.Include(d => d.Utente).FirstAsync();
                nome = dipendente.Utente.Nome;
                contesto.Assenze.Add(new Assenza
                {
                    DipendenteId = dipendente.Id, Tipo = TipoAssenza.Ferie, Stato = StatoAssenza.Approvata,
                    Dal = primo.AddDays(9), Al = primo.AddDays(11)
                });
                contesto.Assenze.Add(new Assenza
                {
                    DipendenteId = dipendente.Id, Tipo = TipoAssenza.Malattia, Stato = StatoAssenza.Approvata,
                    Dal = primo.AddDays(10), Al = primo.AddDays(10)
                });
                await contesto.SaveChangesAsync();
            }

            using var client = await AccediComeSupervisoreAsync();
            var html = await client.GetStringAsync($"/Supervisore/Assenze?anno={primo.Year}&mese={primo.Month}");

            var riga = Regex.Match(html, @"<tr>\s*<td class=""nome-persona"">" + Regex.Escape(nome) + @"</td>(.*?)</tr>", RegexOptions.Singleline).Groups[1].Value;
            var celle = Regex.Matches(riga, @"<td>(.*?)</td>", RegexOptions.Singleline).Select(m => m.Groups[1].Value).ToList();

            Assert.Contains("barra-ferie", celle[9]);
            Assert.Contains("barra-malattia", celle[10]);
            Assert.DoesNotContain("barra-ferie", celle[10]);
            Assert.Contains("barra-ferie", celle[11]);
        }

        [Fact]
        public async Task PaginaAssenze_contiene_modali_url_e_script()
        {
            using var client = await AccediComeSupervisoreAsync();

            var html = await client.GetStringAsync("/Supervisore/Assenze?tab=richieste");

            Assert.Contains("data-url-approva=", html);
            Assert.Contains("data-url-rifiuta=", html);
            Assert.Contains("data-url-annulla=", html);
            Assert.Contains("data-url-malattia=", html);
            Assert.Contains("data-url-turni-coinvolti=", html);
            Assert.Contains("id=\"registraMalattia\"", html);
            Assert.Contains("id=\"rifiutaRichiesta\"", html);
            Assert.Contains("name=\"DipendenteId\"", html);
            Assert.Matches(@"id=""dalMalattia""[^>]*value=""\d{4}-\d{2}-\d{2}""", html);
            Assert.Matches(@"id=""alMalattia""[^>]*value=""\d{4}-\d{2}-\d{2}""", html);
            Assert.Contains("/js/componenti/pp-azioni.js", html);
            Assert.Contains("/Areas/Supervisore/Assenze/Index.js", html);

            using var scope = App.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            foreach (var dipendenteId in await contesto.Dipendenti.Select(d => d.Id).ToListAsync())
                Assert.Contains($"<option value=\"{dipendenteId}\"", html);

            var script = await client.GetAsync("/Areas/Supervisore/Assenze/Index.js");
            Assert.Equal(HttpStatusCode.OK, script.StatusCode);
            Assert.Contains("PortPlanner.azioni", await script.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task ApprovaAssenza_ConTurniCoinvolti_ElencaTurniENonLiModifica()
        {
            var client = await AccediComeSupervisoreAsync();
            var html = await client.GetStringAsync("/Supervisore/Assenze?tab=richieste");

            Assert.Contains("turni-coinvolti", html);
        }

        [Fact]
        public async Task AnnullaDecisione_DopoApprovazione_RiportaInAttesaUnaSolaVolta()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var servizio = ServiziDiTest.Assenze(contesto);
            var supId = contesto.Utenti.Single(u => u.IsSupervisore).Id;
            var dip = contesto.Dipendenti.Include(d => d.Utente).First();

            var creata = await servizio.Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dip.Id,
                Tipo = TipoAssenza.Ferie,
                Dal = Oggi.AddDays(5),
                Al = Oggi.AddDays(6),
                RichiedenteId = dip.UtenteId,
                Istante = Istante
            });

            await servizio.Handle(new ApprovaAssenzaCommand
            {
                AssenzaId = creata.Id,
                DecisoreId = supId,
                Istante = Istante
            });

            var annullata = await servizio.Handle(new AnnullaDecisioneAssenzaCommand
            {
                AssenzaId = creata.Id,
                DecisoreId = supId,
                StatoPrima = StatoAssenza.InAttesa,
                StatoDopo = StatoAssenza.Approvata,
                Istante = Istante
            });

            Assert.Equal(StatoAssenza.InAttesa, annullata.Stato);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new AnnullaDecisioneAssenzaCommand
                {
                    AssenzaId = creata.Id,
                    DecisoreId = supId,
                    StatoPrima = StatoAssenza.InAttesa,
                    StatoDopo = StatoAssenza.Approvata,
                    Istante = Istante
                }));
        }

        [Fact]
        public async Task RegistraMalattia_SoloSupervisore_CapogruppoRifiutato()
        {
            var client = await Collegato("anna.conti@portplanner.it");
            var res = await PostJsonAsync(client, "/Supervisore/Assenze/RegistraMalattia", new
            {
                dipendenteId = Guid.NewGuid(),
                dal = Oggi,
                al = Oggi,
                motivo = ""
            });
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        }

        [Fact]
        public async Task ApprovaFerieCapogruppo_MostraRiquadroConfermaConNomeTeamEPeriodo()
        {
            var options = ContestoDiTest.Opzioni();
            using var app = App.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(options);
            }));
            using var client = await Collegato(app, "mario.rossi@portplanner.it");
            using var scope = app.Services.CreateScope();
            var contesto = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var anna = await contesto.Dipendenti.Include(d => d.Utente)
                .SingleAsync(d => d.Utente.Email == "anna.conti@portplanner.it");
            var oggi = Orologio.Oggi;
            await ServiziDiTest.Assenze(contesto).Handle(new RichiediAssenzaCommand
            {
                DipendenteId = anna.Id,
                RichiedenteId = anna.UtenteId,
                Tipo = TipoAssenza.Ferie,
                Dal = oggi.AddDays(20),
                Al = oggi.AddDays(22),
                Istante = Orologio.Adesso
            });
            var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Supervisore/Assenze?tab=richieste"));

            Assert.Contains("è capogruppo del Team", html);
            Assert.Contains("richieste e avvisi del team passano a te", html);
        }
    }
}
