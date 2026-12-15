using System.Collections.Generic;
using System.Linq;
using System.Net;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;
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

        [Fact]
        public async Task PerMe_OreMostraRiepilogo()
        {
            using var client = await Collegato(Capogruppo);

            var html = await client.GetStringAsync(Pagina);

            Assert.Contains("id=\"ore\"", html);
            Assert.Matches(@"Questa settimana:\s*<strong>\d+ di (36|38) h</strong>", html);
            Assert.Matches(@"Straordinari: \d+ h questa settimana · \d+ di \d+ h nell'anno", html);
        }

        [Fact]
        public async Task PerMe_AssenzeRaggruppatePerStato()
        {
            var dipendenteId = await Db.Dipendenti
                .Where(d => d.Utente.Email == Capogruppo)
                .Select(d => d.Id)
                .SingleAsync();
            Db.Assenze.AddRange(
                new Assenza
                {
                    DipendenteId = dipendenteId,
                    Tipo = TipoAssenza.Permesso,
                    Dal = Orologio.Oggi.AddDays(100),
                    Al = Orologio.Oggi.AddDays(100),
                    Stato = StatoAssenza.InAttesa
                },
                new Assenza
                {
                    DipendenteId = dipendenteId,
                    Tipo = TipoAssenza.Ferie,
                    Dal = Orologio.Oggi.AddDays(110),
                    Al = Orologio.Oggi.AddDays(110),
                    Stato = StatoAssenza.Rifiutata
                });
            await Db.SaveChangesAsync();

            using var client = await Collegato(Capogruppo);
            var html = await client.GetStringAsync(Pagina);

            Assert.Contains("id=\"assenze\"", html);
            Assert.Contains("In attesa", html);
            Assert.Contains("Approvata", html);
            Assert.Contains("Rifiutata", html);
        }

        [Fact]
        public async Task PerMe_RichiedeFeriePerIdentitaCookie()
        {
            using var client = await Collegato(Capogruppo);
            var html = await client.GetStringAsync(Pagina);
            var dal = Orologio.Oggi.AddDays(200);
            var al = dal.AddDays(1);
            const string motivo = "Richiesta capogruppo issue 62";

            using var risposta = await client.PostAsync(
                $"{Pagina}/RichiediAssenza",
                ContenutoRichiesta(Gettone(html), "Ferie", dal, al, motivo));

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Equal($"{Pagina}#assenze", risposta.Headers.Location?.OriginalString);

            var assenza = await Db.Assenze.SingleAsync(a => a.Motivo == motivo);
            Assert.Equal(StatoAssenza.InAttesa, assenza.Stato);
            Assert.Equal(await Db.Dipendenti.Where(d => d.Utente.Email == Capogruppo)
                .Select(d => d.Id).SingleAsync(), assenza.DipendenteId);

            using var supervisore = await Collegato("mario.rossi@portplanner.it");
            var richieste = await supervisore.GetStringAsync("/Supervisore/Assenze?tab=richieste");
            Assert.Contains(motivo, richieste);
        }

        [Fact]
        public async Task PerMe_RifiutaMalattia()
        {
            using var client = await Collegato(Capogruppo);
            var html = await client.GetStringAsync(Pagina);
            var dal = Orologio.Oggi.AddDays(220);

            using var risposta = await client.PostAsync(
                $"{Pagina}/RichiediAssenza",
                ContenutoRichiesta(Gettone(html), "Malattia", dal, dal, "malattia non ammessa"));

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Empty(await Db.Assenze.Where(a => a.Dal == dal && a.Motivo == "malattia non ammessa").ToListAsync());
            var errore = await client.GetStringAsync(risposta.Headers.Location);
            Assert.Contains("La malattia va registrata dal supervisore", errore);
        }

        [Fact]
        public async Task PerMe_NonMostraSegnaComeNonSvolto()
        {
            using var client = await Collegato(Capogruppo);

            var html = await client.GetStringAsync(Pagina);

            Assert.Contains("id=\"ore\"", html);
            Assert.DoesNotContain("Segna come non svolto", html);
        }

        [Fact]
        public async Task PerMe_OreSenzaTurniMostraZero()
        {
            var dipendenteId = await Db.Dipendenti
                .Where(d => d.Utente.Email == Capogruppo)
                .Select(d => d.Id)
                .SingleAsync();
            var turni = await Db.AssegnazioniPersone
                .Where(p => p.DipendenteId == dipendenteId)
                .ToListAsync();
            Db.AssegnazioniPersone.RemoveRange(turni);
            await Db.SaveChangesAsync();

            using var client = await Collegato(Capogruppo);
            var html = await client.GetStringAsync(Pagina);

            Assert.Contains("id=\"ore\"", html);
            Assert.Contains("0 di 36 h", html);
            Assert.Contains("Straordinari: 0 h questa settimana", html);
        }

        [Theory]
        [InlineData(StatoAssenza.InAttesa)]
        [InlineData(StatoAssenza.Approvata)]
        public async Task PerMe_RifiutaRichiestaSovrapposta(StatoAssenza stato)
        {
            var dipendenteId = await Db.Dipendenti
                .Where(d => d.Utente.Email == Capogruppo)
                .Select(d => d.Id)
                .SingleAsync();
            var dal = Orologio.Oggi.AddDays(240);
            Db.Assenze.Add(new Assenza
            {
                DipendenteId = dipendenteId,
                Tipo = TipoAssenza.Ferie,
                Dal = dal,
                Al = dal.AddDays(1),
                Stato = stato
            });
            await Db.SaveChangesAsync();

            using var client = await Collegato(Capogruppo);
            var html = await client.GetStringAsync(Pagina);
            using var risposta = await client.PostAsync(
                $"{Pagina}/RichiediAssenza",
                ContenutoRichiesta(Gettone(html), "Permesso", dal.AddDays(1), dal.AddDays(2), "sovrapposta"));

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Equal(1, await Db.Assenze.CountAsync(a => a.DipendenteId == dipendenteId
                && a.Dal <= dal.AddDays(2) && a.Al >= dal));
            var errore = await client.GetStringAsync(risposta.Headers.Location);
            Assert.Contains("si sovrappone a un'altra assenza", errore);
        }

        private static FormUrlEncodedContent Contenuto(string token, params Slot[] slot) =>
            new(new[]
            {
                new KeyValuePair<string, string>("__RequestVerificationToken", token)
            }.Concat(slot.Select(s => new KeyValuePair<string, string>("Slot", s.ToString()))));

        private static FormUrlEncodedContent ContenutoRichiesta(
            string token, string tipo, DateOnly dal, DateOnly al, string motivo) =>
            new(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Tipo"] = tipo,
                ["Dal"] = dal.ToString("yyyy-MM-dd"),
                ["Al"] = al.ToString("yyyy-MM-dd"),
                ["Motivo"] = motivo
            });
    }
}
