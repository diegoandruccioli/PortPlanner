using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;

namespace PortPlanner.Tests
{
    // Il riepilogo ore del supervisore con il menu ⋯ «Segna come non svolto» (#118), dal browser all'app.
    public class SegnaNonSvoltoWebTests : AppWebDiTest
    {
        private const string Supervisore = "mario.rossi@portplanner.it";

        // Il primo turno del seed è oggi, 0-6: lo slot è già iniziato a qualunque ora; l'ultimo è nel futuro.
        private async Task<(Guid TurnoIniziato, Guid DipendenteIniziato, Guid TurnoFuturo)> Turni()
        {
            var iniziato = await Db.AssegnazioniPersone.AsNoTracking()
                .OrderBy(p => p.AssegnazioneTeam.Data).ThenBy(p => p.AssegnazioneTeam.Slot).FirstAsync();
            var futuro = await Db.AssegnazioniPersone.AsNoTracking()
                .OrderByDescending(p => p.AssegnazioneTeam.Data).FirstAsync();
            return (iniziato.Id, iniziato.DipendenteId, futuro.Id);
        }

        private static async Task<HttpResponseMessage> Invia(HttpClient client, string gettone, string azione, object corpo)
        {
            using var richiesta = new HttpRequestMessage(HttpMethod.Post, $"/Supervisore/Ore/{azione}")
            {
                Content = JsonContent.Create(corpo)
            };
            richiesta.Headers.Add("RequestVerificationToken", gettone);
            return await client.SendAsync(richiesta);
        }

        [Fact]
        public async Task Il_riepilogo_mostra_il_menu_solo_sui_turni_iniziati()
        {
            var (iniziato, dipendente, futuro) = await Turni();
            var client = await Collegato(Supervisore);

            var pagina = await client.GetStringAsync($"/Supervisore/Ore?lavoratore={dipendente}");

            Assert.Contains($"data-non-svolto=\"{iniziato}\"", pagina);
            Assert.DoesNotContain($"data-non-svolto=\"{futuro}\"", pagina);
            Assert.Contains("data-url-segna-non-svolto=", pagina);
        }

        [Fact]
        public async Task Segnando_il_turno_la_pagina_lo_mostra_non_svolto_e_senza_menu()
        {
            var (iniziato, dipendente, _) = await Turni();
            var client = await Collegato(Supervisore);
            var gettone = Gettone(await client.GetStringAsync($"/Supervisore/Ore?lavoratore={dipendente}"));

            var anteprima = await client.GetFromJsonAsync<JsonElement>($"/Supervisore/Ore/AnteprimaNonSvolto?id={iniziato}");
            using var risposta = await Invia(client, gettone, "SegnaNonSvolto", new { assegnazionePersonaId = iniziato });

            Assert.Equal(anteprima.GetProperty("oreSettimanaPrima").GetInt32() - 6, anteprima.GetProperty("oreSettimanaDopo").GetInt32());
            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            Assert.True((await Db.AssegnazioniPersone.AsNoTracking().SingleAsync(p => p.Id == iniziato)).NonSvolto);
            var pagina = await client.GetStringAsync($"/Supervisore/Ore?lavoratore={dipendente}");
            Assert.DoesNotContain($"data-non-svolto=\"{iniziato}\"", pagina);
            Assert.Contains("Non svolto", pagina);
            Assert.Single(await Db.Notifiche.AsNoTracking()
                .Where(n => n.DipendenteId == dipendente && n.Tipo == TipoNotifica.CorrezioneOre).ToListAsync());
        }

        [Fact]
        public async Task Un_turno_futuro_e_rifiutato_con_il_messaggio()
        {
            var (_, dipendente, futuro) = await Turni();
            var client = await Collegato(Supervisore);
            var gettone = Gettone(await client.GetStringAsync($"/Supervisore/Ore?lavoratore={dipendente}"));

            using var risposta = await Invia(client, gettone, "SegnaNonSvolto", new { assegnazionePersonaId = futuro });
            var anteprima = await client.GetAsync($"/Supervisore/Ore/AnteprimaNonSvolto?id={futuro}");

            Assert.Equal(HttpStatusCode.BadRequest, risposta.StatusCode);
            Assert.Contains("non è ancora iniziato", await risposta.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.BadRequest, anteprima.StatusCode);
            Assert.False((await Db.AssegnazioniPersone.AsNoTracking().SingleAsync(p => p.Id == futuro)).NonSvolto);
        }

        [Fact]
        public async Task Un_dipendente_non_puo_segnare_i_turni()
        {
            var (iniziato, _, _) = await Turni();
            var dipendente = await Db.Dipendenti.AsNoTracking().Include(d => d.Utente).FirstAsync(d => d.Utente.Cognome == "Fiore");
            var client = await Collegato(dipendente.Utente.Email);

            using var risposta = await Invia(client, "x", "SegnaNonSvolto", new { assegnazionePersonaId = iniziato });

            Assert.NotEqual(HttpStatusCode.OK, risposta.StatusCode);
            Assert.False((await Db.AssegnazioniPersone.AsNoTracking().SingleAsync(p => p.Id == iniziato)).NonSvolto);
        }
    }
}
