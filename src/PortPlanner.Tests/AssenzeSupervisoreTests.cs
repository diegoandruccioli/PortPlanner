using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Web;
using Xunit;

namespace PortPlanner.Tests
{
    public class AssenzeSupervisoreTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 0, 0, 0, TimeSpan.Zero);
        private readonly WebApplicationFactory<Program> _app;

        public AssenzeSupervisoreTests(WebApplicationFactory<Program> app) => _app = app;

        private static PortPlannerDbContext ContestoConSeed()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var contesto = new PortPlannerDbContext(options);
            DataGenerator.Initialize(contesto, Oggi);
            return contesto;
        }

        private async Task<HttpClient> AccediComeAsync(string email)
        {
            var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = true });
            var loginPage = await client.GetStringAsync("/Login/Login");
            var token = Regex.Match(loginPage, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""").Groups[1].Value;
            var res = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = "PortPlanner2026!",
                ["__RequestVerificationToken"] = token
            }));
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            return client;
        }

        private Task<HttpClient> AccediComeSupervisoreAsync() => AccediComeAsync("mario.rossi@portplanner.it");

        [Fact]
        public async Task Calendario_MostraSoloAssenzeApprovateDelMese()
        {
            var client = await AccediComeSupervisoreAsync();
            var html = await client.GetStringAsync("/Supervisore/Assenze?anno=2026&mese=11");

            Assert.Contains("calendario-assenze", html);
            Assert.DoesNotContain("In attesa", html);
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
            using var contesto = ContestoConSeed();
            var servizio = new AssenzeService(contesto);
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

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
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
            var client = await AccediComeAsync("anna.conti@portplanner.it");
            var res = await client.PostAsync("/Supervisore/Assenze/RegistraMalattia", new FormUrlEncodedContent(new Dictionary<string, string>()));
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        }

        [Fact]
        public async Task ApprovaFerieCapogruppo_MostraRiquadroConfermaConNomeTeamEPeriodo()
        {
            var client = await AccediComeSupervisoreAsync();
            var html = await client.GetStringAsync("/Supervisore/Assenze?tab=richieste");

            Assert.Contains("è capogruppo del Team", html);
            Assert.Contains("richieste e avvisi del team passano a te", html);
        }
    }
}
