using System.Collections.Generic;
using System.Linq;
using System.Net;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    // Verifica la pagina personale desktop del capogruppo.
    public sealed class CapogruppoPerMePaginaTests : AppWebDiTest
    {
        private const string Capogruppo = "anna.conti@portplanner.it";
        private const string Dipendente = "sara.fontana@portplanner.it";
        private const string Pagina = "/Capogruppo/PerMe";

        [Fact]
        public async Task PerMe_RispondeAlCapogruppo_EnegaAlDipendente()
        {
            using var capogruppo = await Collegato(Capogruppo);
            using var rispostaCapogruppo = await capogruppo.GetAsync(Pagina);

            Assert.Equal(HttpStatusCode.OK, rispostaCapogruppo.StatusCode);

            using var dipendente = await Collegato(Dipendente);
            using var rispostaDipendente = await dipendente.GetAsync(Pagina);

            Assert.True(rispostaDipendente.StatusCode == HttpStatusCode.Forbidden
                || rispostaDipendente.StatusCode == HttpStatusCode.Redirect);
        }

        [Fact]
        public async Task PerMe_RottaTurniLegacyRedirigePermanentemente()
        {
            using var client = await Collegato(Capogruppo);

            using var risposta = await client.GetAsync("/Capogruppo/Turni");

            Assert.Equal(HttpStatusCode.MovedPermanently, risposta.StatusCode);
            Assert.Equal("/Capogruppo/PerMe#turni", risposta.Headers.Location?.OriginalString);
        }

        [Fact]
        public async Task PerMe_RaggruppaTurniConDettagli()
        {
            using var client = await Collegato(Capogruppo);

            var html = await client.GetStringAsync(Pagina);

            Assert.Contains($"data-giorno=\"{Orologio.Oggi.AddDays(7):yyyy-MM-dd}\"", html);
            Assert.Contains("Barca D", html);
            Assert.Contains("Sito 2", html);
            Assert.Contains("6 – 12", html);
            Assert.Contains("Gruista", html);
        }

        [Fact]
        public async Task PerMe_MostraProfiloInSolaLettura()
        {
            using var client = await Collegato(Capogruppo);

            var html = await client.GetStringAsync(Pagina);

            Assert.Contains("Anna Conti", html);
            Assert.Contains("Team 2", html);
            Assert.Contains("anna.conti@portplanner.it", html);
            Assert.Contains("Telefono", html);
            Assert.Contains("Email", html);
            Assert.Contains("Patenti", html);
            Assert.DoesNotContain("name=\"Telefono\"", html);
            Assert.DoesNotContain("name=\"Email\"", html);
            Assert.DoesNotContain("type=\"text\"", html);
            Assert.DoesNotContain("type=\"email\"", html);
            Assert.DoesNotContain("type=\"tel\"", html);
        }

        [Fact]
        public async Task PerMe_SalvaQuattroPreferenzeERifiutaDuplicati()
        {
            using var client = await Collegato(Capogruppo);
            using var pagina = await client.GetAsync(Pagina);
            Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
            var token = Gettone(await pagina.Content.ReadAsStringAsync());
            var slot = Enum.GetValues<Slot>();

            using var salvataggio = await client.PostAsync($"{Pagina}/SalvaPreferenze", Contenuto(token, slot));
            Assert.Equal(HttpStatusCode.Redirect, salvataggio.StatusCode);

            var id = await Db.Dipendenti
                .Where(d => d.Utente.Email == Capogruppo)
                .Select(d => d.Id)
                .SingleAsync();
            var preferenze = await Db.PreferenzeSlot
                .Where(p => p.DipendenteId == id)
                .OrderBy(p => p.Slot)
                .Select(p => p.Slot)
                .ToListAsync();
            Assert.Equal(slot, preferenze);

            using var paginaConPreferenze = await client.GetAsync(Pagina);
            var tokenDuplicato = Gettone(await paginaConPreferenze.Content.ReadAsStringAsync());
            using var duplicato = await client.PostAsync(
                $"{Pagina}/SalvaPreferenze",
                Contenuto(tokenDuplicato, Slot.Dalle0Alle6, Slot.Dalle0Alle6));
            Assert.Equal(HttpStatusCode.Redirect, duplicato.StatusCode);

            var preferenzeDopoErrore = await Db.PreferenzeSlot
                .Where(p => p.DipendenteId == id)
                .OrderBy(p => p.Slot)
                .Select(p => p.Slot)
                .ToListAsync();
            Assert.Equal(slot, preferenzeDopoErrore);

            var errore = WebUtility.HtmlDecode(
                await (await client.GetAsync(duplicato.Headers.Location)).Content.ReadAsStringAsync());
            Assert.Contains("onit-toastify-error", errore);
            Assert.Contains("Uno slot preferito non pu", errore);
        }

        [Fact]
        public async Task PerMe_NonMostraDisponibilita()
        {
            using var client = await Collegato(Capogruppo);

            var html = await client.GetStringAsync(Pagina);

            Assert.DoesNotContain("Disponibilità", html);
        }

        private static FormUrlEncodedContent Contenuto(string token, params Slot[] slot) =>
            new(new[]
            {
                new KeyValuePair<string, string>("__RequestVerificationToken", token)
            }.Concat(slot.Select(s => new KeyValuePair<string, string>("Slot", s.ToString()))));
    }
}
