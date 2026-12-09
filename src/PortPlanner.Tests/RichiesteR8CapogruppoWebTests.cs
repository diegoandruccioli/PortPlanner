using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PortPlanner.Domain;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    public sealed partial class RichiesteR8WebTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Il_capogruppo_decide_solo_le_proprie_e_il_gettone_non_e_trasferibile(bool accetta)
        {
            var propria = Prepara("Fontana", "Team 1");
            var altrui = Prepara("Ricci", "Team 2", slot: Slot.Dalle18Alle24);
            using var anna = await Collegato(Capogruppo);
            using var luisa = await Collegato(AltroCapogruppo);
            using var supervisore = await Collegato(Supervisore);
            var lista = WebUtility.HtmlDecode(await anna.GetStringAsync($"{PaginaCapogruppo}?destinatario={altrui.DestinatarioId}"));
            Assert.Contains("Sara Fontana", lista);
            Assert.DoesNotContain("Elena Ricci", lista);
            Assert.Contains("Lavorerà per il Team 1 in questo slot", lista);
            Assert.Contains("id=\"badgeRichieste\"", lista);
            var token = Antiforgery(lista);
            var azione = accetta ? "Accetta" : "Rifiuta";

            using var vietata = await Invia(anna, PaginaCapogruppo, azione, altrui.Id, token);
            Assert.Equal(HttpStatusCode.BadRequest, vietata.StatusCode);
            Assert.Equal(StatoRichiesta.InAttesa, Leggi(altrui.Id).Stato);
            using var esito = await Invia(anna, PaginaCapogruppo, azione, propria.Id, token);
            Assert.Equal(HttpStatusCode.OK, esito.StatusCode);
            var stato = accetta ? StatoRichiesta.Accettata : StatoRichiesta.Rifiutata;
            Assert.Equal(stato, Leggi(propria.Id).Stato);
            Assert.Equal(propria.DestinatarioId, Leggi(propria.Id).DecisoreId);
            var archivio = await anna.GetStringAsync($"{PaginaCapogruppo}?stato={stato}");
            Assert.Contains($"{stato} da te", archivio);
            Assert.DoesNotContain("id=\"badgeRichieste\"", archivio);
            Assert.DoesNotContain("data-decisione=", archivio);
            var gettone = (await esito.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("gettone").GetString();
            var tokenLuisa = Antiforgery(await luisa.GetStringAsync(PaginaCapogruppo));
            using var altroUndo = await Invia(luisa, PaginaCapogruppo, "Annulla", gettone, tokenLuisa);
            Assert.Equal(HttpStatusCode.BadRequest, altroUndo.StatusCode);
            var tokenSupervisore = Antiforgery(await supervisore.GetStringAsync(PaginaSupervisore));
            using var undoSupervisore = await Invia(supervisore, PaginaSupervisore, "Annulla", gettone, tokenSupervisore);
            Assert.Equal(HttpStatusCode.BadRequest, undoSupervisore.StatusCode);
            using var undo = await Invia(anna, PaginaCapogruppo, "Annulla", gettone, token);
            Assert.Equal(HttpStatusCode.OK, undo.StatusCode);
            Assert.Equal(StatoRichiesta.InAttesa, Leggi(propria.Id).Stato);
        }

        [Fact]
        public async Task Il_capogruppo_vede_il_mittente_supervisore_e_il_gettone_scade()
        {
            var richiesta = Prepara("Fontana", "Team 1", dalSupervisore: true);
            using var anna = await Collegato(Capogruppo);
            var pagina = WebUtility.HtmlDecode(await anna.GetStringAsync(PaginaCapogruppo));
            Assert.Contains("da Mario Rossi (supervisore)", pagina);
            Assert.DoesNotContain("Come supervisore puoi", pagina);
            var token = Antiforgery(pagina);
            using var esito = await Invia(anna, PaginaCapogruppo, "Rifiuta", richiesta.Id, token);
            Assert.Equal(HttpStatusCode.OK, esito.StatusCode);
            var gettone = (await esito.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("gettone").GetString();
            _oraGettoni += AnnullaSlotStore.Durata;
            using var undo = await Invia(anna, PaginaCapogruppo, "Annulla", gettone, token);
            Assert.Equal(HttpStatusCode.BadRequest, undo.StatusCode);
            Assert.Equal(StatoRichiesta.Rifiutata, Leggi(richiesta.Id).Stato);
        }

        [Theory]
        [InlineData(PaginaSupervisore)]
        [InlineData(PaginaCapogruppo)]
        public async Task Il_dipendente_non_accede_alle_richieste(string pagina)
        {
            using var dipendente = await Collegato(Dipendente);
            using var esito = await dipendente.GetAsync(pagina);
            Assert.Equal(HttpStatusCode.Redirect, esito.StatusCode);
            Assert.Equal("/AccessoNegato/Index", new Uri(dipendente.BaseAddress, esito.Headers.Location).AbsolutePath);
        }
    }
}
