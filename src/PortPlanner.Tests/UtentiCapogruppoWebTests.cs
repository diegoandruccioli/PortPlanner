using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Assenze;
using PortPlanner.Infrastructure;

namespace PortPlanner.Tests
{
    public class UtentiCapogruppoWebTests : AppWebDiTest
    {
        private const string Pagina = "/Capogruppo/Utenti";
        private const string Anna = "anna.conti@portplanner.it";
        private const string Luigi = "luigi.marini@portplanner.it";

        [Fact]
        public async Task Ricerca_filtri_ordinamento_e_paginazione_contano_solo_il_proprio_team()
        {
            using var client = await Collegato(Anna);
            var anna = await Persona(Anna);
            var esterno = await Persona(Luigi);
            for (var i = 1; i <= 12; i++)
                Db.Dipendenti.Add(new Dipendente
                {
                    TeamId = anna.TeamId, RuoloPrincipale = Ruolo.Operaio,
                    TipoContratto = TipoContratto.AContratto, OreSettimanali = 36,
                    DataInizioContratto = Orologio.Oggi.AddYears(-1),
                    Utente = new Utente { Nome = "Membro", Cognome = $"Zeta{i:00}", Email = $"zeta{i}@portplanner.it" }
                });
            await Db.SaveChangesAsync();

            var prima = await Leggi(client, $"{Pagina}?TeamFiltro={esterno.TeamId}&PageSize=15");
            var seconda = await Leggi(client, $"{Pagina}?Page=2&PageSize=15");
            Assert.Equal(15, Nomi(prima).Length);
            Assert.Equal(new[] { "Membro Zeta11", "Membro Zeta12" }, Nomi(seconda));
            Assert.Empty(Nomi(prima).Intersect(Nomi(seconda)));
            Assert.Contains("17 risultati su 17 lavoratori", prima);
            Assert.Contains("17 risultati su 17 lavoratori", seconda);
            Assert.Contains("Anna Conti", Nomi(prima));
            Assert.DoesNotContain(esterno.Utente.NomeCompleto, prima);
            Assert.DoesNotContain("Team 3", prima);
            Assert.DoesNotContain("name=\"TeamFiltro\"", prima);
            Assert.DoesNotContain("Nuovo lavoratore", prima);
            Assert.DoesNotContain("aria-label=\"Modifica", prima);
            Assert.DoesNotContain("aria-label=\"Elimina", prima);

            var decrescente = await Leggi(client, $"{Pagina}?OrderByDescending=true");
            Assert.Equal("Membro Zeta12", Nomi(decrescente)[0]);
            var secondari = await Leggi(client, $"{Pagina}?Ruolo=Muletista&TipoContratto=AContratto");
            Assert.Contains("Anna Conti", Nomi(secondari));
            var patente = await Leggi(client, $"{Pagina}?SoloConAvvisi=true&FiltroPatente=Muletto%3AScaduta");
            Assert.Equal(new[] { "Giorgio Neri" }, Nomi(patente));
            var ricerca = await Leggi(client, $"{Pagina}?Ricerca=Luigi%20Marini&ConAvvisiSuiTurni=true&TeamFiltro={esterno.TeamId}");
            Assert.Empty(Nomi(ricerca));
            Assert.Contains("0 risultati su 17 lavoratori", ricerca);
            Assert.Contains("Cancella filtri", ricerca);
        }

        [Fact]
        public async Task Il_dettaglio_consulta_turni_ore_patenti_assenze_e_vincoli_senza_azioni_operative()
        {
            using var client = await Collegato(Anna);
            var giorgio = await Persona("giorgio.neri@portplanner.it");
            var oggi = Orologio.Oggi;
            Db.Assenze.Add(new Assenza
            {
                DipendenteId = giorgio.Id, Tipo = TipoAssenza.Permesso, Dal = oggi, Al = oggi.AddDays(1),
                Stato = StatoAssenza.Approvata, Motivo = "Motivo riservato della fixture"
            });
            await Db.SaveChangesAsync();
            var vista = await Leggi(client, Dettaglio(giorgio.Id));
            foreach (var testo in new[] { "Giorgio Neri", giorgio.Utente.Email, "Anagrafica", "Contatti", "Scadenza",
                "Patente muletto scaduta", "Ore settimanali", "Vincoli contrattuali", "Ore lavorate", "Turni futuri",
                "turniFuturi", "turniPassati", "Assenze", "Permesso", "Preferenze di slot", "Il mio team" })
                Assert.Contains(testo, vista);
            Assert.Contains("href=\"/Capogruppo/Team\"", vista);
            Assert.Contains("href=\"/Capogruppo/Utenti\"", vista);
            Assert.DoesNotContain("/Supervisore/", vista);
            Assert.DoesNotContain("DettaglioGiorno", vista);
            Assert.DoesNotContain("Cambia contratto", vista);
            Assert.DoesNotContain("Salva preferenze", vista);
            Assert.DoesNotContain("Motivo riservato della fixture", vista);
            Assert.DoesNotContain(giorgio.Utente.PasswordHash, vista);
        }

        [Fact]
        public async Task Disponibilita_e_modal_sono_raggiungibili_solo_dal_dettaglio_autorizzato()
        {
            using var teamCorretto = await Collegato("alessandro.gallo@portplanner.it");
            using var altroTeam = await Collegato(Anna);
            var luigi = await Persona(Luigi);
            var inizio = Orologio.Oggi.InizioSettimana();
            var url = $"{Dettaglio(luigi.Id)}&settimana={inizio:yyyy-MM-dd}";
            var vista = await Leggi(teamCorretto, url);
            Assert.Contains("Disponibilità settimanale", vista);
            Assert.Contains($"name=\"id\" value=\"{luigi.Id}\"", vista);
            Assert.DoesNotContain("SalvaDisponibilita", vista);
            Assert.Equal(HttpStatusCode.NotFound, (await altroTeam.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await altroTeam.GetAsync(Dettaglio(Guid.NewGuid()))).StatusCode);
            foreach (var azione in new[] { "Disponibilita", "Turni", "Ore", "Vincoli", "Assenze" })
                Assert.Equal(HttpStatusCode.NotFound, (await altroTeam.GetAsync($"{Pagina}/{azione}?id={luigi.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await altroTeam.PostAsync($"{Pagina}/SalvaDisponibilita",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = luigi.Id.ToString() }))).StatusCode);
        }

        [Theory]
        [InlineData("New")]
        [InlineData("Edit")]
        [InlineData("ConfermaEliminazione")]
        [InlineData("Elimina")]
        [InlineData("CambiaContratto")]
        [InlineData("SalvaPreferenze")]
        public async Task Le_azioni_operative_sono_assenti_dall_area_e_protette_nel_supervisore(string azione)
        {
            using var client = await Collegato(Anna);
            var anna = await Persona(Anna);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Pagina}/{azione}?id={anna.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"{Pagina}/{azione}?id={anna.Id}", null)).StatusCode);
            using var risposta = await client.PostAsync($"/Supervisore/Utenti/{azione}?id={anna.Id}", null);
            if (risposta.StatusCode == HttpStatusCode.Redirect)
                Assert.Contains("/AccessoNegato", risposta.Headers.Location!.ToString());
            else
                Assert.Equal(HttpStatusCode.MethodNotAllowed, risposta.StatusCode);
        }

        [Fact]
        public async Task Trasferimenti_e_perdita_del_profilo_valgono_dal_nuovo_accesso()
        {
            using var client = await Collegato(Anna);
            var anna = await Persona(Anna);
            var giorgio = await Persona("giorgio.neri@portplanner.it");
            var luigi = await Persona(Luigi);
            var prima = await Db.Team.SingleAsync(t => t.Id == anna.TeamId);
            var dopo = await Db.Team.SingleAsync(t => t.Id == luigi.TeamId);
            var altroCapogruppo = await Db.Dipendenti.SingleAsync(d => d.Id == dopo.CapogruppoId);
            Assert.Contains("Giorgio Neri", await Leggi(client, Dettaglio(giorgio.Id)));
            giorgio.TeamId = dopo.Id;
            await Db.SaveChangesAsync();
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Dettaglio(giorgio.Id))).StatusCode);
            Assert.DoesNotContain("Giorgio Neri", Nomi(await Leggi(client, Pagina)));

            prima.CapogruppoId = altroCapogruppo.Id;
            altroCapogruppo.TeamId = prima.Id;
            dopo.CapogruppoId = anna.Id;
            anna.TeamId = dopo.Id;
            await Db.SaveChangesAsync();
            using var rientrata = await Collegato(Anna);
            Assert.Contains("Luigi Marini", Nomi(await Leggi(rientrata, Pagina)));
            Assert.Contains("Giorgio Neri", await Leggi(rientrata, Dettaglio(giorgio.Id)));

            dopo.CapogruppoId = giorgio.Id;
            await Db.SaveChangesAsync();
            using var senzaIncarico = await Collegato(Anna);
            using var risposta = await senzaIncarico.GetAsync(Dettaglio(luigi.Id));
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Contains("/AccessoNegato", risposta.Headers.Location!.ToString());
        }

        [Fact]
        public async Task Senza_team_associato_non_mostra_lavoratori()
        {
            using var client = await Collegato(Anna);
            var anna = await Persona(Anna);
            anna.TeamId = null;
            await Db.SaveChangesAsync();
            using var rientrata = await Collegato(Anna);
            Assert.Contains("Nessun team associato", await Leggi(rientrata, Pagina));
            Assert.Equal(HttpStatusCode.NotFound, (await rientrata.GetAsync(Dettaglio(anna.Id))).StatusCode);
        }

        [Fact]
        public async Task Il_core_rifiuta_team_estraneo_e_capogruppo_non_corrispondente()
        {
            using var client = await Collegato(Anna);
            var anna = await Persona(Anna);
            var luigi = await Persona(Luigi);
            var oggi = Orologio.Oggi;
            var service = ServiziDiTest.Anagrafica(Db);
            foreach (var perimetro in new[]
            {
                new PerimetroTeamCapogruppo { TeamId = luigi.TeamId.Value, CapogruppoId = anna.Id },
                new PerimetroTeamCapogruppo { TeamId = anna.TeamId.Value, CapogruppoId = luigi.Id }
            })
            {
                var elenco = await service.Query(new ElencoDipendentiQuery { Oggi = oggi, Perimetro = perimetro });
                Assert.Empty(elenco.Dipendenti);
                Assert.Empty(elenco.TeamDisponibili);
                Assert.Equal(0, elenco.NumeroTotaleLavoratori);
                Assert.Null(await service.Query(new DettaglioDipendenteQuery
                {
                    DipendenteId = anna.Id,
                    Oggi = oggi,
                    Perimetro = perimetro
                }));
                Assert.Null(await service.Query(new TurniLavoratoreQuery
                {
                    DipendenteId = anna.Id,
                    Istante = Orologio.Adesso,
                    Perimetro = perimetro
                }));
            }
        }

        private Task<Dipendente> Persona(string email) => Db.Dipendenti.Include(d => d.Utente)
            .SingleAsync(d => d.Utente.Email == email);

        private static string Dettaglio(Guid id) => $"{Pagina}/Dettaglio?id={id}";

        private static async Task<string> Leggi(HttpClient client, string url) =>
            WebUtility.HtmlDecode(await client.GetStringAsync(url));

        private static string[] Nomi(string html) => Regex.Matches(html, "<a\\b[^>]*class=\"stretched-link\"[^>]*>([^<]+)</a>")
            .Select(m => m.Groups[1].Value).ToArray();
    }
}
