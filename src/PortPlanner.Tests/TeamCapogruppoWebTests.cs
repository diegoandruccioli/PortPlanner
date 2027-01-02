using System.Net;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Tests
{
    public class TeamCapogruppoWebTests : AppWebDiTest
    {
        private const string Pagina = "/Capogruppo/Team";
        private const string Anna = "anna.conti@portplanner.it";

        [Fact]
        public async Task Mostra_solo_il_proprio_team_e_i_suoi_membri_anche_con_id_esterni_nella_query()
        {
            using var client = await Collegato(Anna);
            var anna = await Db.Dipendenti.Include(d => d.Utente).Include(d => d.Patenti).SingleAsync(d => d.Utente.Email == Anna);
            var team = await Db.Team.SingleAsync(t => t.Id == anna.TeamId);
            var esterno = await Db.Dipendenti.Include(d => d.Utente).FirstAsync(d => d.TeamId != null && d.TeamId != team.Id);
            var nomi = (await Db.Dipendenti.Include(d => d.Utente).ToListAsync()).ToLookup(d => d.TeamId);
            var oggi = Orologio.Oggi;
            anna.Patenti.Single(p => p.Tipo == TipoPatente.Gru).Scadenza = oggi.AddDays(-1);
            Db.Assenze.RemoveRange(Db.Assenze.Where(a => a.DipendenteId == anna.Id && a.Dal <= oggi && a.Al >= oggi));
            Db.Assenze.Add(new Assenza
            {
                DipendenteId = anna.Id, Tipo = TipoAssenza.Ferie, Stato = StatoAssenza.Approvata, Dal = oggi, Al = oggi.AddDays(1)
            });
            await Db.SaveChangesAsync();

            var html = WebUtility.HtmlDecode(await client.GetStringAsync(
                $"{Pagina}/Index?teamId={esterno.TeamId}&id={esterno.TeamId}&dipendenteId={esterno.Id}"));
            Assert.Contains($">{team.Nome}</h2>", html);
            foreach (var membro in nomi[team.Id])
                Assert.Contains($"<strong>{membro.Utente.NomeCompleto}</strong>", html);
            foreach (var altro in nomi.Where(g => g.Key != team.Id).SelectMany(g => g))
                Assert.DoesNotContain(altro.Utente.NomeCompleto, html);
            Assert.Contains("Patente gru scaduta", html);
            Assert.Contains("Assente · Ferie ·", html);
            Assert.Contains("h svolte", html);
            Assert.Contains("h assegnate", html);
            Assert.Contains("Gruisti", html);
            Assert.Contains("href=\"/Capogruppo/Team\"", html);
            var contenuto = html[html.IndexOf("<main", StringComparison.Ordinal)..html.IndexOf("</main>", StringComparison.Ordinal)];
            Assert.DoesNotMatch("<(?:button|form|select|a)(?:\\s|>)", contenuto);
            Assert.DoesNotContain("data-sposta-membro", html);
            Assert.DoesNotContain("/Supervisore/Team", html);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Pagina}/Index/{esterno.TeamId}")).StatusCode);
        }

        [Theory]
        [InlineData("Index", HttpStatusCode.MethodNotAllowed)]
        [InlineData("Edit", HttpStatusCode.NotFound)]
        [InlineData("Elimina", HttpStatusCode.NotFound)]
        [InlineData("ModificaAppartenenza", HttpStatusCode.NotFound)]
        public async Task Non_espone_comandi_di_modifica(string azione, HttpStatusCode atteso)
        {
            using var client = await Collegato(Anna);
            using var risposta = await client.PostAsync($"{Pagina}/{azione}",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["nome"] = "Team manomesso" }));
            Assert.Equal(atteso, risposta.StatusCode);
            Assert.False(await Db.Team.AnyAsync(t => t.Nome == "Team manomesso"));
        }

        [Fact]
        public async Task Cambio_di_team_e_perdita_del_profilo_valgono_dal_nuovo_accesso()
        {
            using var client = await Collegato(Anna);
            var anna = await Db.Dipendenti.SingleAsync(d => d.Utente.Email == Anna);
            var prima = await Db.Team.SingleAsync(t => t.Id == anna.TeamId);
            var dopo = await Db.Team.FirstAsync(t => t.Id != prima.Id);
            var altro = await Db.Dipendenti.SingleAsync(d => d.Id == dopo.CapogruppoId);
            Assert.Contains($">{prima.Nome}</h2>", await client.GetStringAsync(Pagina));

            prima.CapogruppoId = altro.Id;
            altro.TeamId = prima.Id;
            dopo.CapogruppoId = anna.Id;
            anna.TeamId = dopo.Id;
            await Db.SaveChangesAsync();
            using var rientrata = await Collegato(Anna);
            var html = WebUtility.HtmlDecode(await rientrata.GetStringAsync(Pagina));
            Assert.Contains($">{dopo.Nome}</h2>", html);
            Assert.DoesNotContain(prima.Nome, html);
            Assert.Contains($"· {dopo.Nome}", html);

            dopo.CapogruppoId = await Db.Dipendenti.Where(d => d.TeamId == dopo.Id && d.Id != anna.Id)
                .Select(d => d.Id).FirstAsync();
            await Db.SaveChangesAsync();
            using var senzaIncarico = await Collegato(Anna);
            using var negato = await senzaIncarico.GetAsync(Pagina);
            Assert.Equal(HttpStatusCode.Redirect, negato.StatusCode);
            Assert.Contains("/AccessoNegato", negato.Headers.Location!.ToString());
        }

        [Fact]
        public async Task Senza_team_associato_mostra_lo_stato_vuoto()
        {
            using var client = await Collegato(Anna);
            var anna = await Db.Dipendenti.SingleAsync(d => d.Utente.Email == Anna);
            var team = await Db.Team.SingleAsync(t => t.Id == anna.TeamId);
            anna.TeamId = null;
            await Db.SaveChangesAsync();
            using var rientrata = await Collegato(Anna);
            var html = await rientrata.GetStringAsync(Pagina);
            Assert.Contains("Nessun team associato", html);
            Assert.DoesNotContain(team.Nome, html);
        }
    }
}
