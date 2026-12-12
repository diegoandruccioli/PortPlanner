using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Web;
using Xunit;

namespace PortPlanner.Tests
{
    /// <summary>
    /// Base dei test che avviano l'app in memoria: un database tutto suo (due app avviate insieme su quello
    /// predefinito possono seminarlo due volte), il login vero e la pulizia finale.
    /// </summary>
    public abstract class AppWebDiTest : IDisposable
    {
        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private IServiceScope _scope;

        protected AppWebDiTest()
        {
            var opzioni = ContestoDiTest.Opzioni();
            App = _fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(servizi =>
            {
                servizi.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                servizi.AddSingleton(opzioni);
                Configura(servizi);
            }));
        }

        /// <summary>L'app avviata sul database isolato della classe di test.</summary>
        protected WebApplicationFactory<Program> App { get; }

        /// <summary>Contesto della classe di test, nello scope aperto alla prima lettura.</summary>
        protected PortPlannerDbContext Db =>
            (_scope ??= App.Services.CreateScope()).ServiceProvider.GetRequiredService<PortPlannerDbContext>();

        /// <summary>Punto in cui una classe sostituisce altri servizi (per esempio uno store con l'orologio finto).</summary>
        protected virtual void Configura(IServiceCollection servizi)
        {
        }

        /// <summary>Client senza redirect automatici, non ancora collegato.</summary>
        protected HttpClient CreaClient() =>
            App.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        /// <summary>Client collegato con l'e-mail data e la password di prova.</summary>
        protected Task<HttpClient> Collegato(string email) => Collegato(App, email);

        /// <summary>Come <see cref="Collegato(string)"/>, ma su un'altra app (per esempio con un database diverso).</summary>
        protected static async Task<HttpClient> Collegato(WebApplicationFactory<Program> app, string email)
        {
            var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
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

        /// <summary>Il token antiforgery del primo campo nascosto della pagina.</summary>
        protected static string Gettone(string html) =>
            Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

        public void Dispose()
        {
            _scope?.Dispose();
            App.Dispose();
            _fabbrica.Dispose();
        }
    }
}
