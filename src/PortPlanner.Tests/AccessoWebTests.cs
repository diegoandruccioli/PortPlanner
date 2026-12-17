using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Web;
using PortPlanner.Web.Areas.Capogruppo;
using PortPlanner.Web.Areas.Dipendente;
using PortPlanner.Web.Areas.Supervisore;

namespace PortPlanner.Tests
{
    // Avvia l'app in memoria e controlla chi può aprire cosa, passando dal login vero.
    // Serve `npm install` in PortPlanner.Web, come per avviare l'app.
    public class AccessoWebTests : AppWebDiTest
    {
        private const string Supervisore = "mario.rossi@portplanner.it";
        private const string Capogruppo = "anna.conti@portplanner.it";
        private const string Dipendente = "sara.fontana@portplanner.it";
        private const string DipendenteAChiamata = "luigi.marini@portplanner.it";

        private static readonly string[] PagineSupervisore =
        {
            "/Supervisore/Home", "/Supervisore/Pianificazione", "/Supervisore/Team", "/Supervisore/Richieste",
            "/Supervisore/Utenti", "/Supervisore/Ore", "/Supervisore/Assenze",
        };

        private static readonly string[] PagineCapogruppo =
        {
            "/Capogruppo/Home", "/Capogruppo/Pianificazione", "/Capogruppo/Team", "/Capogruppo/Richieste",
            "/Capogruppo/Utenti", "/Capogruppo/Avvisi",
            // Gruppo «Per me».
            "/Capogruppo/PerMe#turni", "/Capogruppo/PerMe#ore", "/Capogruppo/PerMe#assenze", "/Capogruppo/PerMe#profilo",
        };

        private static readonly string[] PagineDipendente =
        {
            "/Dipendente/Turni", "/Dipendente/Profilo", "/Dipendente/Profilo/Preferenze"
        };

        [Fact]
        public async Task La_pagina_team_del_capogruppo_richiede_il_login()
        {
            using var client = CreaClient();
            using var risposta = await client.GetAsync("/Capogruppo/Team");
            Assert.StartsWith("/Login/Login", Destinazione(risposta));
        }

        [Fact]
        public async Task Ore_filtra_la_lista_e_mantiene_la_settimana()
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            var html = WebUtility.HtmlDecode(await client.GetStringAsync(
                "/Supervisore/Ore?ricerca=Luigi%20Marini&tipoContratto=AChiamata&settimana=2027-01-02&pagina=12"));
            Assert.Contains("Luigi Marini</a>", html);
            Assert.Contains("Nessuno straordinario (a chiamata)", html);
            Assert.Contains("settimana=2026-12-21", html);
            Assert.Contains("settimana=2027-01-04", html);
            Assert.Contains("settimana=2026-12-28", html);
            Assert.Contains("tipoContratto=AChiamata", html);
            Assert.Contains("1–1 di 1 lavoratori", html);
            var link = Regex.Match(html, "href=\"([^\"]+[?&]lavoratore=[^\"]+)\"").Groups[1].Value;
            var dettaglio = WebUtility.HtmlDecode(await client.GetStringAsync(link));
            Assert.Contains("Riepilogo ore di Luigi Marini", dettaglio);
            Assert.Contains("schedaOreSettimana", dettaglio);
            Assert.Contains("schedaOreMese", dettaglio);
            Assert.Contains("schedaOreAnno", dettaglio);
            Assert.DoesNotContain("Straordinari per mese", dettaglio);
        }

        [Fact]
        public async Task Ore_paginate_mantengono_i_filtri_e_gestiscono_zero_risultati()
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            var pagina = WebUtility.HtmlDecode(await client.GetStringAsync("/Supervisore/Ore?tipoContratto=AContratto&settimana=2026-11-18"));
            Assert.Contains("1–10 di ", pagina);
            Assert.Contains("pagina=2", pagina);
            Assert.Contains("tipoContratto=AContratto", pagina);
            Assert.Contains("settimana=2026-11-16", pagina);
            var vuota = await client.GetStringAsync("/Supervisore/Ore?tipoContratto=AChiamata&viciniAlLimite=true&settimana=2026-11-18");
            Assert.Contains("Nessun lavoratore corrisponde ai filtri", vuota);
        }

        [Theory]
        [InlineData("0001-01-01", HttpStatusCode.OK, false, true)]
        [InlineData("0001-01-14", HttpStatusCode.OK, true, true)]
        [InlineData("9999-12-26", HttpStatusCode.OK, true, false)]
        [InlineData("9999-12-27", HttpStatusCode.BadRequest, false, false)]
        [InlineData("9999-12-31", HttpStatusCode.BadRequest, false, false)]
        [InlineData("non-valida", HttpStatusCode.BadRequest, false, false)]
        public async Task Ore_accetta_solo_settimane_complete(
            string data, HttpStatusCode atteso, bool precedente, bool successiva)
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            var risposta = await client.GetAsync($"/Supervisore/Ore?settimana={data}");
            Assert.Equal(atteso, risposta.StatusCode);
            if (atteso == HttpStatusCode.OK)
            {
                var html = await risposta.Content.ReadAsStringAsync();
                Assert.Equal(precedente, html.Contains("aria-label=\"Settimana precedente\""));
                Assert.Equal(successiva, html.Contains("aria-label=\"Settimana successiva\""));
            }
        }

        [Theory]
        [InlineData(Capogruppo)]
        [InlineData(Dipendente)]
        public async Task Gestione_lavoratori_e_riservata_al_supervisore(string email)
        {
            using var client = await CollegatoSenzaGettone(email);
            var risposta = await client.GetAsync("/Supervisore/Utenti/Nuovo");
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
        }

        [Fact]
        public async Task Salvataggio_lavoratore_richiede_il_login()
        {
            using var client = CreaClient();
            var risposta = await client.PostAsync("/Supervisore/Utenti/Salva", new FormUrlEncodedContent(new Dictionary<string, string>()));
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Contains("/Login/Login", risposta.Headers.Location.ToString());
        }

        [Theory]
        [InlineData("SalvaPreferenze", "Preferenze di slot aggiornate.", false)]
        [InlineData("SalvaDisponibilita", "Disponibilità aggiornata.", false)]
        [InlineData("SalvaPreferenze", null, true)]
        [InlineData("SalvaDisponibilita", null, true)]
        public async Task I_salvataggi_secondari_invalidano_l_annullamento_solo_se_riusciti(
            string azione, string messaggio, bool fallisce)
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            const string percorso = "/Supervisore/Utenti";
            var token = TokenAntiforgery(await client.GetStringAsync($"{percorso}/Nuovo"));
            var dati = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Dati.Nome"] = "Giulia",
                ["Dati.Cognome"] = "Prova",
                ["Dati.Email"] = $"r14-{Guid.NewGuid():N}@portplanner.it",
                ["Dati.RuoloPrincipale"] = nameof(Ruolo.Operaio),
                ["Dati.TipoContratto"] = nameof(TipoContratto.AChiamata)
            };
            var dettaglio = Destinazione(await client.PostAsync($"{percorso}/Salva", new FormUrlEncodedContent(dati)));
            var id = Regex.Match(dettaglio, "[0-9a-f-]{36}").Value;
            var modulo = await client.GetStringAsync($"{percorso}/Modifica?id={id}");
            dati["Dati.Versione"] = Regex.Match(modulo, "name=\"Dati.Versione\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
            dati["Dati.Nome"] = "Giuliana";
            var modifica = await client.PostAsync($"{percorso}/Salva?id={id}", new FormUrlEncodedContent(dati));
            Assert.Equal(dettaglio, Destinazione(modifica));

            var campi = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
            if (azione == "SalvaPreferenze")
                campi["slot"] = fallisce ? "slot-non-valido" : nameof(Slot.Dalle6Alle12);
            else
                campi["settimana"] = fallisce ? "2000-01-03" :
                    Regex.Match(modulo, "type=\"hidden\" name=\"settimana\" value=\"([^\"]+)\"").Groups[1].Value;
            var esito = await client.PostAsync($"{percorso}/{azione}?id={id}", new FormUrlEncodedContent(campi));
            if (fallisce)
            {
                Assert.Equal(HttpStatusCode.BadRequest, esito.StatusCode);
                var html = await client.GetStringAsync(dettaglio);
                Assert.Contains("AnnullaModifica", html);
                var ripristino = await client.PostAsync($"{percorso}/AnnullaModifica?id={id}",
                    new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
                Assert.Contains("Dati precedenti ripristinati.", await client.GetStringAsync(Destinazione(ripristino)));
                return;
            }

            var pagina = WebUtility.HtmlDecode(await client.GetStringAsync(Destinazione(esito)));
            Assert.Contains(messaggio, pagina);
            Assert.Contains("Giuliana Prova", pagina);
            Assert.DoesNotContain("AnnullaModifica", pagina);
            Assert.DoesNotContain("AnnullaCreazione", pagina);
            foreach (var annulla in new[] { "AnnullaModifica", "AnnullaCreazione" })
            {
                var obsoleto = await client.PostAsync($"{percorso}/{annulla}?id={id}",
                    new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
                Assert.Equal(HttpStatusCode.Conflict, obsoleto.StatusCode);
            }
        }

        [Theory]
        [InlineData("Dettaglio")]
        [InlineData("Modifica")]
        public async Task Mostra_disponibilita_mantiene_lavoratore_e_settimana(string azione)
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            var id = await Db.Dipendenti.Where(d => d.Utente.Email == DipendenteAChiamata).Select(d => d.Id).SingleAsync();
            var percorso = $"/Supervisore/Utenti/{azione}";
            var html = await client.GetStringAsync($"{percorso}?id={id}");
            var mostra = Assert.Single(Regex.Matches(html, "<form[^>]*>.*?</form>", RegexOptions.Singleline)
                .Select(m => m.Value).Where(f => f.Contains(">Mostra</button>")));
            Assert.Contains("method=\"get\"", mostra);
            Assert.Contains($"action=\"{percorso}\"", mostra);
            Assert.Contains($"type=\"hidden\" name=\"id\" value=\"{id}\"", mostra);

            var data = Regex.Match(mostra, "name=\"settimana\" value=\"([^\"]+)\"").Groups[1].Value;
            var lunedi = DateOnly.ParseExact(data, "yyyy-MM-dd").AddDays(7);
            var pagina = await client.GetStringAsync($"{percorso}?id={id}&settimana={lunedi:yyyy-MM-dd}");
            Assert.Contains($"name=\"settimana\" value=\"{lunedi:yyyy-MM-dd}\"", pagina);
            Assert.Contains($"action=\"/Supervisore/Utenti/SalvaDisponibilita?id={id}\"", pagina);
            for (var i = 0; i < 7; i++)
                Assert.Contains($"name=\"disponibili\" value=\"{lunedi.AddDays(i):yyyy-MM-dd}\"", pagina);
        }

        [Fact]
        public async Task Salva_disponibilita_dopo_il_cambio_settimana_aggiorna_il_giorno_scelto()
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            var id = await Db.Dipendenti.Where(d => d.Utente.Email == DipendenteAChiamata).Select(d => d.Id).SingleAsync();
            const string percorso = "/Supervisore/Utenti";
            var html = await client.GetStringAsync($"{percorso}/Modifica?id={id}");
            var data = Regex.Match(html, "type=\"date\" name=\"settimana\" value=\"([^\"]+)\"").Groups[1].Value;
            var lunedi = DateOnly.ParseExact(data, "yyyy-MM-dd").AddDays(14);
            var pagina = await client.GetStringAsync($"{percorso}/Modifica?id={id}&settimana={lunedi:yyyy-MM-dd}");
            var modulo = Assert.Single(Regex.Matches(pagina, "<form[^>]*>.*?</form>", RegexOptions.Singleline)
                .Select(m => m.Value).Where(f => f.Contains("SalvaDisponibilita")));
            Assert.Contains("method=\"post\"", modulo);
            var azione = Regex.Match(modulo, "action=\"([^\"]+)\"").Groups[1].Value;
            Assert.Equal($"{percorso}/SalvaDisponibilita?id={id}", azione);
            var settimana = Regex.Match(modulo, "name=\"settimana\" value=\"([^\"]+)\"").Groups[1].Value;
            Assert.Equal($"{lunedi:yyyy-MM-dd}", settimana);
            var campi = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = TokenAntiforgery(modulo),
                ["settimana"] = settimana,
                ["disponibili"] = settimana
            };
            var risposta = await client.PostAsync(azione, new FormUrlEncodedContent(campi));
            var dettaglio = await client.GetStringAsync(Destinazione(risposta));
            Assert.Contains("Disponibilità aggiornata.", WebUtility.HtmlDecode(dettaglio));
            Assert.Matches($"name=\"disponibili\" value=\"{settimana}\"[^>]*checked", dettaglio);
        }

        [Fact]
        public async Task Modifica_lavoratore_rende_un_primario_e_tre_form_post_separati()
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var id = await db.Dipendenti.Where(d => d.Utente.Email == DipendenteAChiamata).Select(d => d.Id).SingleAsync();
            var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/Supervisore/Utenti/Modifica?id={id}"));
            var formPost = Regex.Matches(html, "<form[^>]*>.*?</form>", RegexOptions.Singleline)
                .Select(m => m.Value).Where(f => f.Contains("/Supervisore/Utenti/") && f.Contains("method=\"post\"")).ToArray();

            Assert.Equal(3, formPost.Length);
            Assert.All(formPost, f =>
            {
                Assert.Single(Regex.Matches(f, "<form"));
                Assert.NotEmpty(TokenAntiforgery(f));
            });
            Assert.Matches("class=\"btn btn-primary\">Salva</button>", formPost[0]);
            Assert.Matches("class=\"btn btn-outline-primary mt-3\">Salva preferenze</button>", formPost[1]);
            Assert.Matches("class=\"btn btn-outline-primary mt-3\">Salva disponibilità</button>", formPost[2]);
            Assert.All(formPost.Skip(1), f => Assert.DoesNotContain("name=\"Dati.", f));
            Assert.Contains("Hai modifiche anagrafiche non salvate.", html);
        }

        [Fact]
        public async Task Utenti_affianca_un_icona_al_badge_nessuna_patente()
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            var html = await client.GetStringAsync("/Supervisore/Utenti?ricerca=Carlo%20Fiore");
            Assert.Matches("<i class=\"fa-solid fa-ban[^\"]*\" aria-hidden=\"true\"></i>Nessuna patente</span>", html);
        }

        [Theory]
        [InlineData(Supervisore, "password sbagliata", "Email o password errate")]
        [InlineData("", "", "Inserisci l'email.")]
        [InlineData("", "", "Inserisci la password.")]
        public async Task Un_accesso_non_riuscito_dice_perche(string email, string password, string atteso)
        {
            using var client = App.CreateClient();

            var risposta = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["Email"] = email, ["Password"] = password, ["RememberMe"] = "false" }));
            var html = WebUtility.HtmlDecode(await risposta.Content.ReadAsStringAsync());

            Assert.Contains(atteso, html);
        }

        [Fact]
        public async Task Il_cambio_lingua_del_template_non_esiste_piu()
        {
            using var client = CreaClient();

            var risposta = await client.PostAsync("/Home/ChangeLanguageTo",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["cultureName"] = "it-IT" }));

            Assert.Equal(HttpStatusCode.NotFound, risposta.StatusCode);
        }

        private static Task<HttpResponseMessage> InviaLogin(HttpClient client, string email, string returnUrl = null)
        {
            var campi = new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = DataGenerator.PasswordDiProva,
                ["RememberMe"] = "false",
            };
            if (returnUrl != null)
                campi["ReturnUrl"] = returnUrl;

            return client.PostAsync("/Login/Login", new FormUrlEncodedContent(campi));
        }

        [Fact]
        public async Task Il_dettaglio_supervisore_mostra_la_finestra_del_cambio_contratto()
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var id = await db.Dipendenti.Where(d => d.Utente.Cognome == "Neri")
                .Select(d => d.Id).SingleAsync();
            var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/Supervisore/Utenti/Dettaglio?id={id}"));

            Assert.Contains("Cambia contratto ›", html);
            Assert.Contains("id=\"cambiaContratto\"", html);
            Assert.Contains("__RequestVerificationToken", html);
            Assert.DoesNotMatch(@">[^<]*Dalle\d+Alle\d+", html);
        }

        [Fact]
        public async Task Anna_conti_mostra_il_blocco_del_capogruppo_a_chiamata()
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var id = await db.Dipendenti.Where(d => d.Utente.Cognome == "Conti")
                .Select(d => d.Id).SingleAsync();
            var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/Supervisore/Utenti/Dettaglio?id={id}"));

            Assert.Contains("è capogruppo del Team 2", html);
            Assert.Contains("disabled", html);
        }

        [Fact]
        public async Task Il_POST_cambia_Neri_a_chiamata_e_si_puo_annullare()
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var neri = await db.Dipendenti.Include(d => d.Utente).Include(d => d.Team)
                .Where(d => d.Utente.Cognome == "Neri").SingleAsync();
            var pagina = await client.GetStringAsync($"/Supervisore/Utenti/Dettaglio?id={neri.Id}");
            var token = TokenAntiforgery(pagina);
            var versione = Regex.Match(pagina, "name=\"versione\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

            var risposta = await client.PostAsync($"/Supervisore/Utenti/CambiaContratto?id={neri.Id}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["nuovoTipo"] = nameof(TipoContratto.AChiamata),
                    ["versione"] = versione
                }));
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            var dettaglio = WebUtility.HtmlDecode(await client.GetStringAsync(Destinazione(risposta)));
            Assert.Contains("prima: a contratto, 36 h", dettaglio);
            Assert.True(await db.Notifiche.AnyAsync(n =>
                n.DipendenteId == neri.Id && n.Tipo == TipoNotifica.ContrattoCambiato));
            Assert.True(await db.Avvisi.AnyAsync(a =>
                a.Tipo == TipoAvvisoInformativo.CambioContratto
                && a.CapogruppoId == neri.Team.CapogruppoId));

            var annulla = await client.PostAsync($"/Supervisore/Utenti/AnnullaCambioContratto?id={neri.Id}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token
                }));
            Assert.Equal(HttpStatusCode.Redirect, annulla.StatusCode);
            Assert.Equal(TipoContratto.AContratto,
                await db.Dipendenti.Where(d => d.Id == neri.Id).Select(d => d.TipoContratto).SingleAsync());
        }

        [Fact]
        public async Task Il_POST_Luigi_38_e_senza_ore_gestiscono_l_annullamento()
        {
            using var client = await CollegatoSenzaGettone(Supervisore);
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var luigi = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Marini");
            var pagina = await client.GetStringAsync($"/Supervisore/Utenti/Dettaglio?id={luigi.Id}");
            var token = TokenAntiforgery(pagina);
            var versione = Regex.Match(pagina, "name=\"versione\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

            var senzaOre = await client.PostAsync($"/Supervisore/Utenti/CambiaContratto?id={luigi.Id}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["nuovoTipo"] = nameof(TipoContratto.AContratto),
                    ["versione"] = versione
                }));
            Assert.Equal(HttpStatusCode.Redirect, senzaOre.StatusCode);
            var errore = WebUtility.HtmlDecode(
                await client.GetStringAsync(Destinazione(senzaOre)));
            Assert.Contains("Seleziona 36 o 38 ore settimanali.", errore);
            Assert.Equal(TipoContratto.AChiamata,
                await db.Dipendenti.Where(d => d.Id == luigi.Id).Select(d => d.TipoContratto).SingleAsync());

            var con38 = await client.PostAsync($"/Supervisore/Utenti/CambiaContratto?id={luigi.Id}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["nuovoTipo"] = nameof(TipoContratto.AContratto),
                    ["oreSettimanali"] = "38",
                    ["versione"] = versione
                }));
            Assert.Equal(HttpStatusCode.Redirect, con38.StatusCode);
            Assert.Equal(TipoContratto.AContratto,
                await db.Dipendenti.Where(d => d.Id == luigi.Id).Select(d => d.TipoContratto).SingleAsync());
            Assert.Equal(38, await db.Dipendenti.Where(d => d.Id == luigi.Id).Select(d => d.OreSettimanali).SingleAsync());
        }

        [Fact]
        public async Task Un_capogruppo_non_esegue_cambio_o_annullamento_contratto()
        {
            using var client = await CollegatoSenzaGettone(Capogruppo);
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var neri = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Neri");
            var iniziale = neri.TipoContratto;

            var cambio = await client.PostAsync($"/Supervisore/Utenti/CambiaContratto?id={neri.Id}",
                new FormUrlEncodedContent(new Dictionary<string, string>()));
            var annulla = await client.PostAsync($"/Supervisore/Utenti/AnnullaCambioContratto?id={neri.Id}",
                new FormUrlEncodedContent(new Dictionary<string, string>()));

            Assert.Equal(HttpStatusCode.Redirect, cambio.StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, annulla.StatusCode);
            Assert.Equal(iniziale,
                await db.Dipendenti.Where(d => d.Id == neri.Id).Select(d => d.TipoContratto).SingleAsync());
        }

        private async Task<HttpClient> CollegatoSenzaGettone(string email)
        {
            var client = CreaClient();
            var risposta = await InviaLogin(client, email);
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            return client;
        }

        private static string Destinazione(HttpResponseMessage risposta)
        {
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            var url = risposta.Headers.Location;
            return url.IsAbsoluteUri ? url.AbsolutePath : url.OriginalString;
        }

        private static string TokenAntiforgery(string html) =>
            Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")
                .Groups[1].Value;

        // Gli indirizzi delle voci della barra laterale, nell'ordine in cui compaiono.
        private static string[] VociDelMenu(string html)
        {
            var nav = Regex.Match(html, "<nav class=\"nav nav-pills.*?</nav>", RegexOptions.Singleline).Value;
            return Regex.Matches(nav, "href=\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToArray();
        }

        // La Home di un'area ha l'indirizzo accorciato: /Supervisore invece di /Supervisore/Home.
        private static string[] IndirizziAttesi(string[] pagine) =>
            pagine.Select(p => p.EndsWith("/Home") ? p[..^"/Home".Length] : p).ToArray();

        public static TheoryData<string, string> Consentite()
        {
            var dati = new TheoryData<string, string>();
            foreach (var pagina in PagineSupervisore) dati.Add(Supervisore, pagina);
            foreach (var pagina in PagineCapogruppo) dati.Add(Capogruppo, pagina);
            foreach (var pagina in PagineDipendente) dati.Add(Dipendente, pagina);
            return dati;
        }

        public static TheoryData<string, string> Vietate()
        {
            var dati = new TheoryData<string, string>();
            foreach (var pagina in PagineSupervisore)
            {
                dati.Add(Capogruppo, pagina);
                dati.Add(Dipendente, pagina);
            }
            foreach (var pagina in PagineCapogruppo)
            {
                dati.Add(Supervisore, pagina);
                dati.Add(Dipendente, pagina);
            }
            dati.Add(Supervisore, "/Capogruppo/Utenti/Dettaglio");
            dati.Add(Dipendente, "/Capogruppo/Utenti/Dettaglio");
            return dati;
        }

        [Theory]
        [MemberData(nameof(Consentite))]
        public async Task Il_profilo_giusto_apre_la_pagina(string email, string pagina)
        {
            var client = await CollegatoSenzaGettone(email);

            var risposta = await client.GetAsync(pagina);

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
        }

        [Theory]
        [MemberData(nameof(Vietate))]
        public async Task Un_altro_profilo_viene_mandato_ad_accesso_negato(string email, string pagina)
        {
            var client = await CollegatoSenzaGettone(email);

            var risposta = await client.GetAsync(pagina);

            Assert.Equal("/AccessoNegato/Index", Destinazione(risposta));
        }

        [Theory]
        [InlineData("/Supervisore/Utenti")]
        [InlineData("/Capogruppo/Utenti/Dettaglio")]
        [InlineData("/Capogruppo/Avvisi")]
        [InlineData("/Dipendente/Turni")]
        [InlineData("/AccessoNegato/Index")]
        public async Task Senza_accesso_si_va_al_login(string pagina)
        {
            var risposta = await CreaClient().GetAsync(pagina);

            Assert.Equal("/Login/Login", Destinazione(risposta));
        }

        [Theory]
        [InlineData(Capogruppo, "Capogruppo")]
        [InlineData(Dipendente, "Dipendente")]
        public async Task La_pagina_di_accesso_negato_risponde_403_con_un_messaggio_chiaro(string email, string profilo)
        {
            var client = await CollegatoSenzaGettone(email);

            var risposta = await client.GetAsync("/AccessoNegato/Index");
            var html = WebUtility.HtmlDecode(await risposta.Content.ReadAsStringAsync());

            Assert.Equal(HttpStatusCode.Forbidden, risposta.StatusCode);
            Assert.Contains($"Questa pagina non è disponibile per il profilo {profilo}.", html);
            Assert.Contains("Torna alla home", html);
        }

        [Fact]
        public async Task Il_supervisore_ha_il_suo_menu_con_la_voce_attiva()
        {
            var client = await CollegatoSenzaGettone(Supervisore);

            var html = await client.GetStringAsync("/Supervisore/Team");

            Assert.Equal(IndirizziAttesi(PagineSupervisore), VociDelMenu(html));
            Assert.Matches("aria-current=\"page\"\\s+href=\"/Supervisore/Team\"", html);
            Assert.Single(Regex.Matches(html, "aria-current=\"page\""));
            Assert.Contains("Mario Rossi", html);
        }

        [Fact]
        public async Task Il_capogruppo_ha_il_suo_menu()
        {
            var client = await CollegatoSenzaGettone(Capogruppo);

            var html = await client.GetStringAsync("/Capogruppo/Home");

            Assert.Equal(IndirizziAttesi(PagineCapogruppo), VociDelMenu(html));
            Assert.Contains("Anna Conti", html);
            // L'intestazione del secondo gruppo sta tra Avvisi e I miei turni.
            Assert.Matches("(?s)href=\"/Capogruppo/Avvisi\".*>Per me<.*href=\"/Capogruppo/PerMe#turni\"", html);
            Assert.Single(Regex.Matches(html, ">Per me<"));
        }

        [Fact]
        public async Task MenuCapogruppo_CollegaPerMe()
        {
            var client = await CollegatoSenzaGettone(Capogruppo);

            var html = await client.GetStringAsync("/Capogruppo/Home");

            Assert.Contains("href=\"/Capogruppo/PerMe#turni\"", html);
            Assert.Contains("href=\"/Capogruppo/PerMe#ore\"", html);
            Assert.Contains("href=\"/Capogruppo/PerMe#assenze\"", html);
            Assert.Contains("href=\"/Capogruppo/PerMe#profilo\"", html);
            Assert.DoesNotContain("href=\"/Capogruppo/Profilo\"", html);
        }

        [Fact]
        public async Task Il_menu_del_supervisore_non_ha_gruppi()
        {
            var client = await CollegatoSenzaGettone(Supervisore);

            var html = await client.GetStringAsync("/Supervisore/Home");

            Assert.DoesNotContain(">Per me<", html);
        }

        [Fact]
        public async Task La_pagina_turni_del_dipendente_non_ha_la_barra_laterale()
        {
            var client = await CollegatoSenzaGettone(Dipendente);

            var html = await client.GetStringAsync("/Dipendente/Turni");

            Assert.DoesNotContain("barraLaterale", html);
            Assert.Contains("Sara Fontana", html);
            Assert.Contains("Prossimi turni", html);
            Assert.DoesNotContain("Disponibilità", html);
            Assert.Contains("Profilo", html);
            Assert.Contains("href=\"/Dipendente/Profilo\"", html);
        }

        [Fact]
        public async Task La_navigazione_a_chiamata_mostra_la_voce_disponibilita()
        {
            var client = await CollegatoSenzaGettone(DipendenteAChiamata);

            var html = await client.GetStringAsync("/Dipendente/Turni");

            Assert.Contains("Disponibilità", html);
            Assert.Contains("href=\"/Dipendente/Disponibilita\"", html);
            Assert.Contains("Profilo", html);
            Assert.Contains("href=\"/Dipendente/Profilo\"", html);
            Assert.DoesNotContain("Disponibilità non inviata", html);
            Assert.DoesNotContain(">Imposta<", html);
            Assert.DoesNotContain("Le mie ore", html);
        }

        [Theory]
        [InlineData(Dipendente, false)]
        [InlineData(DipendenteAChiamata, true)]
        public async Task Richiedi_assenza_mostra_la_barra_del_contratto_e_profilo_attivo(string email, bool aChiamata)
        {
            using var client = await CollegatoSenzaGettone(email);

            var html = await client.GetStringAsync("/Dipendente/Assenze/Richiedi");

            Assert.Equal(aChiamata, html.Contains("href=\"/Dipendente/Disponibilita\"", StringComparison.Ordinal));
            Assert.Contains("aria-current=\"page\" href=\"/Dipendente/Profilo\"", html);
            Assert.DoesNotContain("aria-current=\"page\" href=\"/Dipendente/Turni\"", html);
        }

        [Theory]
        [InlineData(Dipendente, true)]
        [InlineData(DipendenteAChiamata, false)]
        public async Task Il_profilo_e_le_preferenze_sono_raggiungibili_con_entrambi_i_contratti(string email, bool mostraOre)
        {
            var client = await CollegatoSenzaGettone(email);
            var profilo = await client.GetAsync("/Dipendente/Profilo");
            var htmlProfilo = await profilo.Content.ReadAsStringAsync();
            var preferenze = await client.GetAsync("/Dipendente/Profilo/Preferenze");
            var htmlPreferenze = await preferenze.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, profilo.StatusCode);
            Assert.Equal(HttpStatusCode.OK, preferenze.StatusCode);
            Assert.Contains("aria-current=\"page\" href=\"/Dipendente/Profilo\"", htmlProfilo);
            Assert.Contains("aria-current=\"page\" href=\"/Dipendente/Profilo\"", htmlPreferenze);
            Assert.Equal(mostraOre, htmlProfilo.Contains("pp-profilo-ore", StringComparison.Ordinal));
            Assert.Contains("Telefono", htmlProfilo);
            Assert.Contains("Email", htmlProfilo);
            Assert.Contains("Salva preferenze", htmlPreferenze);
            Assert.Equal(4, Regex.Matches(htmlPreferenze, "class=\"pp-profilo-slot-chip\"").Count);
            if (email == Dipendente)
                Assert.Contains("Nessuna patente", htmlProfilo);
        }

        [Fact]
        public async Task Il_pulsante_Esci_e_un_form_post_con_token_antiforgery()
        {
            var client = await CollegatoSenzaGettone(Dipendente);

            var html = await client.GetStringAsync("/Dipendente/Profilo");
            var form = Regex.Match(html,
                "<form(?=[^>]*action=\"/Login/Logout\")[^>]*>.*?</form>",
                RegexOptions.Singleline).Value;

            Assert.NotEmpty(form);
            Assert.Contains("method=\"post\"", form);
            Assert.Contains("__RequestVerificationToken", form);
            Assert.Contains(">Esci</button>", form);
        }

        // Il form di uscita del desktop sta nel layout, quello del dipendente nel profilo: vanno provati entrambi.
        [Theory]
        [InlineData(Supervisore, "/Supervisore/Home")]
        [InlineData(Capogruppo, "/Capogruppo/Home")]
        public async Task Esci_dal_desktop_chiude_la_sessione(string email, string pagina)
        {
            using var client = await CollegatoSenzaGettone(email);

            var html = await client.GetStringAsync(pagina);
            var form = Regex.Match(html, "<form[^>]*id=\"POST_LogOut\"[^>]*>.*?</form>", RegexOptions.Singleline).Value;
            var gettone = Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

            var uscita = await client.PostAsync("/Login/Logout",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = gettone }));

            Assert.Equal(HttpStatusCode.Redirect, uscita.StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(pagina)).StatusCode);
        }

        [Fact]
        public async Task Pagina_di_errore_e_anonima_e_senza_dettagli()
        {
            using var client = CreaClient();

            var risposta = await client.GetAsync("/Home/Error");
            var html = await risposta.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            Assert.Contains("Si è verificato un errore", html);
            Assert.Contains("href=\"/Dashboard", html);
            Assert.DoesNotContain("Exception", html);
            Assert.DoesNotContain("   at ", html);
        }

        [Fact]
        public async Task Dopo_il_logout_il_cookie_non_apre_piu_le_pagine_protette()
        {
            using var client = await CollegatoSenzaGettone(Dipendente);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Dipendente/Profilo")).StatusCode);

            var logout = await client.PostAsync("/Login/Logout", new FormUrlEncodedContent(new Dictionary<string, string>()));

            Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
            var dopo = await client.GetAsync("/Dipendente/Profilo");
            Assert.Equal(HttpStatusCode.Redirect, dopo.StatusCode);
            Assert.Contains("/Login/Login", dopo.Headers.Location.ToString());
        }

        [Fact]
        public async Task Dipendente_a_chiamata_apre_la_disponibilita()
        {
            var client = await CollegatoSenzaGettone(DipendenteAChiamata);

            var risposta = await client.GetAsync("/Dipendente/Disponibilita");
            var html = await risposta.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            Assert.Contains("Salva disponibilità", html);
            Assert.Contains("aria-current=\"page\"", html);
            Assert.Equal(7, Regex.Matches(html, "role=\"switch\"").Count);
        }

        [Fact]
        public async Task Toast_dipendente_mostra_esito_errore_e_annulla_POST()
        {
            using var client = await CollegatoSenzaGettone(DipendenteAChiamata);
            var pagina = await client.GetStringAsync("/Dipendente/Profilo/Preferenze");
            var salvata = await client.PostAsync("/Dipendente/Profilo/Preferenze", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = TokenAntiforgery(pagina),
                    ["Slot"] = "Dalle6Alle12"
                }));
            var htmlSuccesso = WebUtility.HtmlDecode(
                await (await client.GetAsync(Destinazione(salvata))).Content.ReadAsStringAsync());
            var formAnnulla = Regex.Match(htmlSuccesso,
                "<form(?=[^>]*action=\"[^\"]*AnnullaPreferenze\")[^>]*>.*?</form>", RegexOptions.Singleline).Value;

            Assert.Contains("text-bg-success", htmlSuccesso);
            Assert.Contains("fa-circle-check", htmlSuccesso);
            Assert.Contains("Preferenze di slot salvate correttamente", htmlSuccesso);
            Assert.NotEmpty(formAnnulla);
            Assert.Contains("method=\"post\"", formAnnulla);
            Assert.Contains("__RequestVerificationToken", formAnnulla);
            var annullamento = await client.PostAsync("/Dipendente/Profilo/AnnullaPreferenze",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = TokenAntiforgery(formAnnulla)
                }));
            Assert.Equal(HttpStatusCode.Redirect, annullamento.StatusCode);
            var htmlRipristino = WebUtility.HtmlDecode(
                await (await client.GetAsync(Destinazione(annullamento))).Content.ReadAsStringAsync());
            Assert.Contains("Preferenze di slot ripristinate.", htmlRipristino);

            using var clientErrore = await CollegatoSenzaGettone(DipendenteAChiamata);
            var paginaErrore = await clientErrore.GetStringAsync("/Dipendente/Profilo/Preferenze");
            var errore = await clientErrore.PostAsync("/Dipendente/Profilo/Preferenze", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = TokenAntiforgery(paginaErrore),
                    ["Slot"] = "SlotNonValido"
                }));
            var htmlErrore = WebUtility.HtmlDecode(
                await (await clientErrore.GetAsync(Destinazione(errore))).Content.ReadAsStringAsync());

            Assert.Contains("text-bg-danger", htmlErrore);
            Assert.Contains("fa-circle-exclamation", htmlErrore);
            Assert.Contains("Le preferenze inviate non sono valide.", htmlErrore);
        }

        [Fact]
        public async Task Annulla_monouso_rifiuta_secondo_utilizzo()
        {
            using var client = await CollegatoSenzaGettone(DipendenteAChiamata);
            var pagina = await client.GetStringAsync("/Dipendente/Profilo/Preferenze");
            await client.PostAsync("/Dipendente/Profilo/Preferenze", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = TokenAntiforgery(pagina),
                    ["Slot"] = "Dalle6Alle12"
                }));
            var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Dipendente/Profilo"));
            var form = Regex.Match(html,
                "<form(?=[^>]*action=\"[^\"]*AnnullaPreferenze\")[^>]*>.*?</form>", RegexOptions.Singleline).Value;
            Assert.NotEmpty(form);
            var token = TokenAntiforgery(form);
            var contenuto = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token
            });

            var primo = await client.PostAsync("/Dipendente/Profilo/AnnullaPreferenze", contenuto);
            Assert.Equal(HttpStatusCode.Redirect, primo.StatusCode);
            var secondo = await client.PostAsync("/Dipendente/Profilo/AnnullaPreferenze",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
            Assert.Equal(HttpStatusCode.Redirect, secondo.StatusCode);
            var risposta = WebUtility.HtmlDecode(
                await (await client.GetAsync(Destinazione(secondo))).Content.ReadAsStringAsync());
            Assert.Contains("L'annullamento non è più disponibile.", risposta);
        }

        [Fact]
        public async Task Snapshot_non_applicabile_ad_altro_dipendente()
        {
            using var client = await CollegatoSenzaGettone(DipendenteAChiamata);
            var pagina = await client.GetStringAsync("/Dipendente/Profilo/Preferenze");
            var tokenPreferenze = TokenAntiforgery(pagina);
            var profilo = await client.GetStringAsync("/Dipendente/Profilo");
            var tokenLogout = TokenAntiforgery(profilo);
            var salvata = await client.PostAsync("/Dipendente/Profilo/Preferenze", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = tokenPreferenze,
                    ["Slot"] = "Dalle6Alle12"
                }));
            Assert.Equal(HttpStatusCode.Redirect, salvata.StatusCode);

            var logout = await client.PostAsync("/Login/Logout", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = tokenLogout }));
            Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await InviaLogin(client, Dipendente)).StatusCode);

            var paginaAltro = await client.GetStringAsync("/Dipendente/Profilo/Preferenze");
            var annulla = await client.PostAsync("/Dipendente/Profilo/AnnullaPreferenze", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = TokenAntiforgery(paginaAltro) }));

            Assert.Equal(HttpStatusCode.Redirect, annulla.StatusCode);
            var esito = WebUtility.HtmlDecode(
                await (await client.GetAsync(Destinazione(annulla))).Content.ReadAsStringAsync());
            Assert.Contains("L'annullamento non è più disponibile.", esito);
        }

        [Fact]
        public async Task Ripristino_disponibilita_rifiuta_stato_modificato()
        {
            using var client = await CollegatoSenzaGettone(DipendenteAChiamata);
            var html = await client.GetStringAsync("/Dipendente/Disponibilita");
            var token = TokenAntiforgery(html);
            var settimana = Regex.Match(html, "name=\"InizioSettimana\" value=\"([^\"]+)\"").Groups[1].Value;
            var date = Regex.Matches(html, "name=\"Giorni\\[(\\d+)\\]\\.Data\" value=\"([^\"]+)\"");
            var campi = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["InizioSettimana"] = settimana
            };
            var modificabili = new List<(int Indice, DateOnly Data, bool Disponibile)>();
            foreach (Match match in date)
            {
                var indice = int.Parse(match.Groups[1].Value);
                var data = DateOnly.Parse(match.Groups[2].Value);
                var interruttore = Regex.Match(html, $"<input[^>]*id=\"giorno-{indice}\"[^>]*>");
                var disponibile = interruttore.Value.Contains("checked", StringComparison.Ordinal);
                campi[$"Giorni[{indice}].Data"] = data.ToString("yyyy-MM-dd");
                campi[$"Giorni[{indice}].Disponibile"] = disponibile.ToString().ToLowerInvariant();
                if (!interruttore.Value.Contains("disabled", StringComparison.Ordinal))
                    modificabili.Add((indice, data, disponibile));
            }

            var salvataggio = await client.PostAsync("/Dipendente/Disponibilita/Salva", new FormUrlEncodedContent(campi));
            Assert.Equal(HttpStatusCode.Redirect, salvataggio.StatusCode);
            var annullaConSnapshot = await client.PostAsync("/Dipendente/Disponibilita/AnnullaDisponibilita",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["InizioSettimana"] = settimana
                }));
            Assert.Equal(HttpStatusCode.Redirect, annullaConSnapshot.StatusCode);
            var toastRipristino = WebUtility.HtmlDecode(
                await (await client.GetAsync(Destinazione(annullaConSnapshot))).Content.ReadAsStringAsync());
            Assert.Contains("Disponibilità ripristinata.", toastRipristino);

            var nuovoSalvataggio = await client.PostAsync("/Dipendente/Disponibilita/Salva",
                new FormUrlEncodedContent(campi));
            Assert.Equal(HttpStatusCode.Redirect, nuovoSalvataggio.StatusCode);
            var giorno = Assert.Single(modificabili.OrderBy(g => g.Indice).Take(1));
            bool statoModificato;
            using (var scope = App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var dipendente = await db.Dipendenti.Include(d => d.Utente)
                    .SingleAsync(d => d.Utente.Email == "luigi.marini@portplanner.it");
                var riga = await db.DisponibilitaGiorni.SingleOrDefaultAsync(d =>
                    d.DipendenteId == dipendente.Id && d.Data == giorno.Data);
                statoModificato = !giorno.Disponibile;
                if (riga == null)
                    db.DisponibilitaGiorni.Add(new PortPlanner.Domain.DisponibilitaGiorno
                    {
                        DipendenteId = dipendente.Id, Data = giorno.Data, Disponibile = statoModificato
                    });
                else
                    riga.Disponibile = statoModificato;
                await db.SaveChangesAsync();
            }

            var annulla = await client.PostAsync("/Dipendente/Disponibilita/AnnullaDisponibilita",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["InizioSettimana"] = settimana
                }));

            Assert.Equal(HttpStatusCode.Redirect, annulla.StatusCode);
            using var verifica = App.Services.CreateScope();
            var dbVerifica = verifica.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var persona = await dbVerifica.Dipendenti.Include(d => d.Utente)
                .SingleAsync(d => d.Utente.Email == "luigi.marini@portplanner.it");
            Assert.Equal(statoModificato, await dbVerifica.DisponibilitaGiorni
                .Where(d => d.DipendenteId == persona.Id && d.Data == giorno.Data)
                .Select(d => d.Disponibile).SingleAsync());
        }

        [Fact]
        public async Task Ripristino_preferenze_rifiuta_stato_modificato()
        {
            using var client = await CollegatoSenzaGettone(DipendenteAChiamata);
            var html = await client.GetStringAsync("/Dipendente/Profilo/Preferenze");
            var token = TokenAntiforgery(html);
            var salvataggio = await client.PostAsync("/Dipendente/Profilo/Preferenze", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["Slot"] = "Dalle6Alle12"
                }));
            Assert.Equal(HttpStatusCode.Redirect, salvataggio.StatusCode);

            using (var scope = App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var dipendente = await db.Dipendenti.Include(d => d.Utente)
                    .SingleAsync(d => d.Utente.Email == "luigi.marini@portplanner.it");
                var riga = await db.PreferenzeSlot.SingleAsync(p => p.DipendenteId == dipendente.Id);
                riga.Slot = PortPlanner.Domain.Slot.Dalle12Alle18;
                await db.SaveChangesAsync();
            }

            var annulla = await client.PostAsync("/Dipendente/Profilo/AnnullaPreferenze",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token
                }));

            Assert.Equal(HttpStatusCode.Redirect, annulla.StatusCode);
            using var verifica = App.Services.CreateScope();
            var dbVerifica = verifica.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var persona = await dbVerifica.Dipendenti.Include(d => d.Utente)
                .SingleAsync(d => d.Utente.Email == "luigi.marini@portplanner.it");
            Assert.Equal(PortPlanner.Domain.Slot.Dalle12Alle18, await dbVerifica.PreferenzeSlot
                .Where(p => p.DipendenteId == persona.Id).Select(p => p.Slot).SingleAsync());
        }

        [Fact]
        public async Task Disponibilita_fuori_intervallo_reindirizza()
        {
            using var client = await CollegatoSenzaGettone(DipendenteAChiamata);

            HttpResponseMessage risposta = null;
            var errore = await Record.ExceptionAsync(async () =>
                risposta = await client.GetAsync("/Dipendente/Disponibilita?inizioSettimana=9999-12-27"));

            Assert.Null(errore);
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            var destinazione = Destinazione(risposta);
            Assert.StartsWith("/Dipendente/Disponibilita", destinazione);
            Assert.DoesNotContain("9999-12-27", destinazione);
            var pagina = await client.GetAsync(destinazione);
            Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
            var html = WebUtility.HtmlDecode(await pagina.Content.ReadAsStringAsync());
            Assert.Contains("text-bg-danger", html);
            Assert.Contains("fuori dall'intervallo", html);
        }

        [Fact]
        public async Task Dipendente_a_contratto_viene_reindirizzato_ai_turni_dalla_disponibilita()
        {
            var client = await CollegatoSenzaGettone(Dipendente);

            var risposta = await client.GetAsync("/Dipendente/Disponibilita");

            Assert.Equal("/Dipendente/Turni", Destinazione(risposta));
        }

        [Theory]
        [InlineData(Supervisore, "/Supervisore")]
        [InlineData(Capogruppo, "/Capogruppo")]
        public async Task Un_altro_profilo_nell_area_dipendente_va_alla_propria_home(string email, string home)
        {
            var client = await CollegatoSenzaGettone(email);

            var risposta = await client.GetAsync("/Dipendente/Turni");

            Assert.Equal(home, Destinazione(risposta));
        }

        [Fact]
        public async Task La_dashboard_manda_il_dipendente_alla_schermata_turni()
        {
            var client = await CollegatoSenzaGettone(Dipendente);

            var risposta = await client.GetAsync("/Dashboard/Index");

            Assert.Equal("/Dipendente/Turni", Destinazione(risposta));
        }

        [Theory]
        [InlineData(Supervisore, "/Supervisore")]
        [InlineData(Capogruppo, "/Capogruppo")]
        public async Task La_dashboard_manda_alla_home_del_profilo(string email, string home)
        {
            var client = await CollegatoSenzaGettone(email);

            var risposta = await client.GetAsync("/Dashboard/Index");

            Assert.Equal(home, Destinazione(risposta));
        }

        [Theory]
        [InlineData("https://sito-esterno.example/")]
        [InlineData("//sito-esterno.example/")]
        public async Task Dopo_il_login_non_si_va_su_un_sito_esterno(string returnUrl)
        {
            var risposta = await InviaLogin(CreaClient(), Supervisore, returnUrl);

            Assert.Equal("/Dashboard/Index", Destinazione(risposta));
        }

        [Fact]
        public async Task Chi_e_gia_collegato_non_viene_mandato_su_un_sito_esterno()
        {
            var client = await CollegatoSenzaGettone(Supervisore);

            var risposta = await client.GetAsync("/Login/Login?returnUrl=https://sito-esterno.example/");

            Assert.Equal("/Dashboard/Index", Destinazione(risposta));
        }

        [Fact]
        public async Task Dopo_il_login_si_torna_alla_pagina_richiesta()
        {
            var risposta = await InviaLogin(CreaClient(), Supervisore, "/Supervisore/Team");

            Assert.Equal("/Supervisore/Team", Destinazione(risposta));
        }

        [Fact]
        public async Task La_home_del_supervisore_ha_i_dati_del_seed_e_i_collegamenti()
        {
            var client = await CollegatoSenzaGettone(Supervisore);

            var html = await client.GetStringAsync("/Supervisore/Home");
            var dati = await client.GetStringAsync("/Supervisore/Home/Dati");

            Assert.Contains("Vista Live", html);
            Assert.Contains("\"barca\":\"Barca A\"", dati);
            var radice = JsonDocument.Parse(dati).RootElement;
            var griglia = radice.GetProperty("griglia");
            Assert.Equal(7, griglia.GetProperty("colonne").GetArrayLength());
            // La Barca F arriva dopo la settimana mostrata.
            Assert.DoesNotContain("\"Barca F\"", griglia.GetRawText());

            // I collegamenti della pagina si aprono davvero e portano i parametri giusti.
            var righe = griglia.GetProperty("righe").EnumerateArray().ToList();
            var cella = righe[0].GetProperty("celle")[0].GetProperty("url").GetString();
            var barra = righe[0].GetProperty("barre")[0].GetProperty("url").GetString();
            var sito = radice.GetProperty("sitiAdesso")[0].GetProperty("url").GetString();

            Assert.Matches("^/Supervisore/DettaglioGiorno[?]barcaId=[0-9a-f-]{36}&data=[0-9]{4}-[0-9]{2}-[0-9]{2}$", cella);
            Assert.Matches("^/Supervisore/GestioneBarca[?]barcaId=[0-9a-f-]{36}$", barra);
            Assert.Matches("^/Supervisore/LiveSito[?]sitoId=[0-9a-f-]{36}$", sito);
            foreach (var url in new[] { cella, barra, sito })
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(url)).StatusCode);
        }

        [Theory]
        [InlineData(Capogruppo)]
        [InlineData(Dipendente)]
        public async Task I_dati_della_home_del_supervisore_sono_solo_suoi(string email)
        {
            var client = await CollegatoSenzaGettone(email);

            var risposta = await client.GetAsync("/Supervisore/Home/Dati");

            Assert.Equal("/AccessoNegato/Index", Destinazione(risposta));
        }

        [Theory]
        [InlineData(Supervisore, "Supervisore", true)]
        [InlineData(Capogruppo, "Capogruppo", true)]
        [InlineData(Capogruppo, "Supervisore", false)]
        [InlineData(Supervisore, "Capogruppo", false)]
        [InlineData(Dipendente, "Supervisore", false)]
        [InlineData(Dipendente, "Capogruppo", false)]
        public async Task La_live_sito_e_riservata_al_profilo_della_sua_area(string email, string area, bool autorizzato)
        {
            using var client = await CollegatoSenzaGettone(email);
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var sitoId = await db.Siti.Where(s => s.Ordine == 1).Select(s => s.Id).SingleAsync();
            using var risposta = await client.GetAsync($"/{area}/LiveSito?sitoId={sitoId}");

            if (autorizzato)
                Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            else
                Assert.Equal("/AccessoNegato/Index", Destinazione(risposta));
        }

        // Chi aggiunge una pagina in un'area deve derivare dal controller base, altrimenti resta aperta a tutti.
        [Theory]
        [InlineData("Supervisore", typeof(SupervisoreBaseController))]
        [InlineData("Capogruppo", typeof(CapogruppoBaseController))]
        [InlineData("Dipendente", typeof(DipendenteBaseController))]
        public void Ogni_controller_di_un_area_e_protetto(string area, Type controllerBase)
        {
            var controller = typeof(Startup).Assembly.GetTypes()
                .Where(t => t.Namespace == $"PortPlanner.Web.Areas.{area}" && typeof(Controller).IsAssignableFrom(t) && t.IsPublic && !t.IsAbstract)
                .Where(t => t.Name.EndsWith("Controller"))
                .ToList();

            Assert.NotEmpty(controller);
            Assert.All(controller, t => Assert.True(controllerBase.IsAssignableFrom(t), $"{t.Name} non deriva da {controllerBase.Name}"));
        }

        private Guid AggiungiNotifica(string email, TipoNotifica tipo, string titolo, string link = null, bool letto = false)
        {
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var dipendenteId = db.Dipendenti
                .Where(d => d.Utente.Email == email)
                .Select(d => d.Id)
                .Single();
            var notifica = new Notifica
            {
                DipendenteId = dipendenteId,
                Tipo = tipo,
                Titolo = titolo,
                Dettaglio = "Dettaglio di prova.",
                Link = link,
                Letto = letto,
                Data = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero)
            };
            db.Notifiche.Add(notifica);
            db.SaveChanges();
            return notifica.Id;
        }

        private Guid AggiungiAvviso(string email, string titolo, string link = null, bool letto = false)
        {
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var capogruppoId = db.Team
                .Where(t => t.DataArchiviazione == null && t.Capogruppo.Utente.Email == email)
                .Select(t => t.CapogruppoId.Value)
                .Single();
            var avviso = new Avviso
            {
                CapogruppoId = capogruppoId,
                Tipo = TipoAvvisoInformativo.TeamInseritoInBarcaGestita,
                Titolo = titolo,
                Dettaglio = "Dettaglio di prova.",
                Link = link,
                Letto = letto,
                Data = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.FromHours(1))
            };
            db.Avvisi.Add(avviso);
            db.SaveChanges();
            return avviso.Id;
        }

        private string CapogruppoSenzaAvvisi()
        {
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            return db.Team
                .Where(t => t.DataArchiviazione == null && t.CapogruppoId != null
                    && !db.Avvisi.Any(a => a.CapogruppoId == t.CapogruppoId))
                .Select(t => t.Capogruppo.Utente.Email)
                .First();
        }

        private string AltroCapogruppo(string email)
        {
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            return db.Team
                .Where(t => t.DataArchiviazione == null && t.CapogruppoId != null
                    && t.Capogruppo.Utente.Email != email)
                .Select(t => t.Capogruppo.Utente.Email)
                .First();
        }

        [Fact]
        public async Task Capogruppo_Avvisi_filtra_team_e_aggiorna_conteggi()
        {
            AggiungiAvviso(Capogruppo, "Avviso del team");
            AggiungiAvviso(Capogruppo, "Avviso già letto", letto: true);
            AggiungiAvviso(AltroCapogruppo(Capogruppo), "Avviso estraneo");
            int tutti;
            int nonLetti;
            using (var scope = App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                var id = db.Team.Where(t => t.Capogruppo.Utente.Email == Capogruppo)
                    .Select(t => t.CapogruppoId.Value).Single();
                tutti = db.Avvisi.Count(a => a.CapogruppoId == id);
                nonLetti = db.Avvisi.Count(a => a.CapogruppoId == id && !a.Letto);
            }

            using var client = await CollegatoSenzaGettone(Capogruppo);
            var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Capogruppo/Avvisi"));

            Assert.Contains("Avviso del team", html);
            Assert.DoesNotContain("Avviso estraneo", html);
            Assert.Contains($"Non letti ({nonLetti})", html);
            Assert.Contains($"Tutti ({tutti})", html);
            Assert.Contains($"<span id=\"badgeAvvisi\" class=\"pp-sidebar-badge \">{nonLetti}</span>", html);
        }

        [Fact]
        public async Task Avvisi_lista_vuota_e_link_non_valido()
        {
            var email = CapogruppoSenzaAvvisi();
            using var client = await CollegatoSenzaGettone(email);
            var paginaVuota = await client.GetStringAsync("/Capogruppo/Avvisi");
            Assert.Contains("Nessun avviso", WebUtility.HtmlDecode(paginaVuota));

            var id = AggiungiAvviso(email, "Link non valido", "https://esterno.example/percorso");
            var barcaId = Guid.NewGuid();
            var idValido = AggiungiAvviso(email, "Link valido",
                $"/Capogruppo/GestioneBarca?barcaId={barcaId}");
            var token = TokenAntiforgery(paginaVuota);
            var click = await client.PostAsync("/Capogruppo/Avvisi/Apri", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["id"] = id.ToString()
                }));

            Assert.Equal("/Capogruppo", Destinazione(click));

            var clickValido = await client.PostAsync("/Capogruppo/Avvisi/Apri", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["id"] = idValido.ToString()
                }));
            Assert.Equal($"/Capogruppo/GestioneBarca?barcaId={barcaId}", Destinazione(clickValido));
        }

        [Fact]
        public async Task Avvisi_segna_singolo_tutti_e_annulla()
        {
            var idSingolo = AggiungiAvviso(Capogruppo, "Avviso singolo", "/Capogruppo");
            var idTutti = AggiungiAvviso(Capogruppo, "Avviso da segnare tutti");
            var idAltro = AggiungiAvviso(AltroCapogruppo(Capogruppo), "Avviso altro team");
            using var client = await CollegatoSenzaGettone(Capogruppo);
            var pagina = await client.GetStringAsync("/Capogruppo/Avvisi");
            var token = TokenAntiforgery(pagina);

            var singolo = await client.PostAsync("/Capogruppo/Avvisi/Apri", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["id"] = idSingolo.ToString()
                }));
            Assert.Equal("/Capogruppo", Destinazione(singolo));

            using (var scope = App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                Assert.True(db.Avvisi.Single(a => a.Id == idSingolo).Letto);
            }

            var tutteLette = await client.PostAsync("/Capogruppo/Avvisi/SegnaTutteLette",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token
                }));
            Assert.Equal("/Capogruppo/Avvisi", Destinazione(tutteLette));

            var paginaDopo = WebUtility.HtmlDecode(await client.GetStringAsync("/Capogruppo/Avvisi"));
            var formAnnulla = Regex.Match(paginaDopo,
                "<form(?=[^>]*action=\"[^\"]*AnnullaSegnaTutteLette\")[^>]*>.*?</form>", RegexOptions.Singleline).Value;
            Assert.NotEmpty(formAnnulla);
            var annulla = await client.PostAsync("/Capogruppo/Avvisi/AnnullaSegnaTutteLette",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = TokenAntiforgery(formAnnulla)
                }));
            Assert.Equal("/Capogruppo/Avvisi", Destinazione(annulla));

            using (var scope = App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                Assert.True(db.Avvisi.Single(a => a.Id == idSingolo).Letto);
                Assert.False(db.Avvisi.Single(a => a.Id == idTutti).Letto);
                Assert.False(db.Avvisi.Single(a => a.Id == idAltro).Letto);
            }

            var secondoAnnulla = await client.PostAsync("/Capogruppo/Avvisi/AnnullaSegnaTutteLette",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = TokenAntiforgery(paginaDopo)
                }));
            var esitoSecondo = WebUtility.HtmlDecode(
                await (await client.GetAsync(Destinazione(secondoAnnulla))).Content.ReadAsStringAsync());
            var messaggioErrore = Regex.Match(esitoSecondo,
                """className:'onit-toastify onit-toastify-error'.*?text:("(?:\\.|[^"\\])*")""",
                RegexOptions.Singleline);
            Assert.True(messaggioErrore.Success);
            Assert.Equal("L'annullamento non è più disponibile.",
                JsonSerializer.Deserialize<string>(messaggioErrore.Groups[1].Value));
        }

        [Fact]
        public async Task Capogruppo_che_cede_team_non_vede_avvisi_storici_e_nuovo_capogruppo_non_vede_precedenti()
        {
            Guid idAvviso;
            Guid idCapogruppoPrecedente;
            string nuovaEmail;
            using (var scope = App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                idCapogruppoPrecedente = db.Dipendenti.Include(d => d.Utente)
                    .Single(d => d.Utente.Email == Capogruppo).Id;
                var team = db.Team.Include(t => t.Membri).ThenInclude(m => m.Utente)
                    .Single(t => t.DataArchiviazione == null && t.CapogruppoId == idCapogruppoPrecedente);
                var precedente = team.CapogruppoId.Value;
                var nuovo = team.Membri.First(m => m.Id != precedente && m.TipoContratto == TipoContratto.AContratto);
                nuovaEmail = nuovo.Utente.Email;
                var avviso = new Avviso
                {
                    CapogruppoId = precedente,
                    Tipo = TipoAvvisoInformativo.TeamInseritoInBarcaGestita,
                    Titolo = "Avviso del periodo precedente",
                    Dettaglio = "Storico del capogruppo precedente.",
                    Data = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.FromHours(1))
                };
                db.Avvisi.Add(avviso);
                team.CapogruppoId = nuovo.Id;
                db.SaveChanges();
                idAvviso = avviso.Id;
            }

            using var clientPrecedente = await CollegatoSenzaGettone(Capogruppo);
            var paginaPrecedente = await clientPrecedente.GetAsync("/Capogruppo/Avvisi");
            Assert.NotEqual(HttpStatusCode.OK, paginaPrecedente.StatusCode);
            Assert.DoesNotContain("Avviso del periodo precedente",
                WebUtility.HtmlDecode(await paginaPrecedente.Content.ReadAsStringAsync()));

            using var clientNuovo = await CollegatoSenzaGettone(nuovaEmail);
            var paginaNuovo = WebUtility.HtmlDecode(await clientNuovo.GetStringAsync("/Capogruppo/Avvisi"));
            Assert.DoesNotContain("Avviso del periodo precedente", paginaNuovo);
            Assert.Contains("Nessun avviso", paginaNuovo);

            using var scopeVerifica = App.Services.CreateScope();
            var dbVerifica = scopeVerifica.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            Assert.Equal(idCapogruppoPrecedente,
                dbVerifica.Avvisi.Single(a => a.Id == idAvviso).CapogruppoId);
        }

        [Fact]
        public async Task Notifiche_pagina_carica_il_client_in_tempo_reale()
        {
            using var client = await Collegato(Dipendente);
            var html = await client.GetStringAsync("/Dipendente/Notifiche");

            Assert.Contains("/js/componenti/pp-tempo-reale.js", html);
        }

        [Fact]
        public async Task Notifiche_click_con_link_non_valido_usa_mappatura_per_tipo()
        {
            var idAssoluto = AggiungiNotifica(Dipendente, TipoNotifica.ContrattoCambiato, "Contratto cambiato", "https://sito-esterno.example/phish");
            var idVuoto = AggiungiNotifica(Dipendente, TipoNotifica.FerieApprovate, "Ferie approvate", "");
            using var client = await CollegatoSenzaGettone(Dipendente);

            var pagina = await client.GetAsync("/Dipendente/Notifiche");
            Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
            var token = TokenAntiforgery(await pagina.Content.ReadAsStringAsync());

            var clickContratto = await client.PostAsync("/Dipendente/Notifiche/Apri", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["id"] = idAssoluto.ToString()
                }));
            Assert.Equal("/Dipendente/Profilo", Destinazione(clickContratto));

            var clickFerie = await client.PostAsync("/Dipendente/Notifiche/Apri", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["id"] = idVuoto.ToString()
                }));
            Assert.Equal("/Dipendente/Turni", Destinazione(clickFerie));

            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            Assert.True(db.Notifiche.Single(n => n.Id == idAssoluto).Letto);
            Assert.True(db.Notifiche.Single(n => n.Id == idVuoto).Letto);
        }

        [Theory]
        [InlineData("non-letti", "/Dipendente/Notifiche?filtro=non-letti")]
        [InlineData("tutte", "/Dipendente/Notifiche?filtro=tutte")]
        [InlineData("arbitrario", "/Dipendente/Notifiche")]
        public async Task Notifiche_segna_tutte_preserva_solo_filtri_validi(string filtro, string destinazione)
        {
            AggiungiNotifica(Dipendente, TipoNotifica.NuovoTurno, "Notifica da leggere");
            using var client = await CollegatoSenzaGettone(Dipendente);
            var html = await client.GetStringAsync($"/Dipendente/Notifiche?filtro={filtro}");
            var valoreAtteso = filtro == "arbitrario" ? "" : filtro;
            Assert.Contains($"name=\"filtro\" value=\"{valoreAtteso}\"", html);

            var risposta = await client.PostAsync("/Dipendente/Notifiche/SegnaTutteLette", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = TokenAntiforgery(html),
                    ["filtro"] = filtro
                }));

            Assert.Equal(destinazione, Destinazione(risposta));
        }

        [Fact]
        public async Task Notifiche_annulla_mantiene_filtro_anche_con_snapshot_scaduto()
        {
            AggiungiNotifica(Dipendente, TipoNotifica.NuovoTurno, "Notifica da leggere");
            using var client = await CollegatoSenzaGettone(Dipendente);
            var html = await client.GetStringAsync("/Dipendente/Notifiche?filtro=non-letti");
            var segna = await client.PostAsync("/Dipendente/Notifiche/SegnaTutteLette", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = TokenAntiforgery(html),
                    ["filtro"] = "non-letti"
                }));
            var pagina = Destinazione(segna);
            Assert.Equal("/Dipendente/Notifiche?filtro=non-letti", pagina);
            var dopo = await client.GetStringAsync(pagina);
            var form = Regex.Match(dopo, "<form(?=[^>]*action=\"[^\"]*AnnullaSegnaTutteLette\")[^>]*>.*?</form>",
                RegexOptions.Singleline).Value;
            Assert.Contains("name=\"filtro\" value=\"non-letti\"", form);
            var campi = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = TokenAntiforgery(form),
                ["filtro"] = "non-letti"
            };

            var annulla = await client.PostAsync("/Dipendente/Notifiche/AnnullaSegnaTutteLette", new FormUrlEncodedContent(campi));
            Assert.Equal(pagina, Destinazione(annulla));
            var scaduto = await client.PostAsync("/Dipendente/Notifiche/AnnullaSegnaTutteLette", new FormUrlEncodedContent(campi));
            Assert.Equal(pagina, Destinazione(scaduto));
            var errore = WebUtility.HtmlDecode(await client.GetStringAsync(Destinazione(scaduto)));
            Assert.Contains("L'annullamento non è più disponibile.", errore);
        }

        [Fact]
        public async Task Notifiche_annulla_segna_tutte_lette_e_monouso()
        {
            var id1 = AggiungiNotifica(Dipendente, TipoNotifica.NuovoTurno, "Nuovo turno 1");
            var id2 = AggiungiNotifica(Dipendente, TipoNotifica.TurnoModificato, "Turno modificato 2");
            using var client = await CollegatoSenzaGettone(Dipendente);

            var pagina = await client.GetAsync("/Dipendente/Notifiche");
            Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
            var htmlIniziale = await pagina.Content.ReadAsStringAsync();
            var token = TokenAntiforgery(htmlIniziale);

            var segnaTutte = await client.PostAsync("/Dipendente/Notifiche/SegnaTutteLette", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
            Assert.Equal("/Dipendente/Notifiche", Destinazione(segnaTutte));

            var htmlDopo = WebUtility.HtmlDecode(await client.GetStringAsync("/Dipendente/Notifiche"));
            var formAnnulla = Regex.Match(htmlDopo,
                "<form(?=[^>]*action=\"[^\"]*AnnullaSegnaTutteLette\")[^>]*>.*?</form>", RegexOptions.Singleline).Value;
            Assert.NotEmpty(formAnnulla);
            var tokenAnnulla = TokenAntiforgery(formAnnulla);

            var primoAnnulla = await client.PostAsync("/Dipendente/Notifiche/AnnullaSegnaTutteLette", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = tokenAnnulla }));
            Assert.Equal("/Dipendente/Notifiche", Destinazione(primoAnnulla));

            using (var scope = App.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
                Assert.False(db.Notifiche.Single(n => n.Id == id1).Letto);
                Assert.False(db.Notifiche.Single(n => n.Id == id2).Letto);
            }

            var secondoAnnulla = await client.PostAsync("/Dipendente/Notifiche/AnnullaSegnaTutteLette", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = tokenAnnulla }));
            var esitoSecondo = WebUtility.HtmlDecode(
                await (await client.GetAsync(Destinazione(secondoAnnulla))).Content.ReadAsStringAsync());
            Assert.Contains("L'annullamento non è più disponibile.", esitoSecondo);
        }

        [Fact]
        public async Task Notifiche_annulla_rifiuta_snapshot_di_altro_utente()
        {
            var idAltro = AggiungiNotifica(DipendenteAChiamata, TipoNotifica.NuovoTurno, "Turno chiamato");
            using var client = await CollegatoSenzaGettone(DipendenteAChiamata);

            var paginaChiamato = await client.GetAsync("/Dipendente/Notifiche");
            Assert.Equal(HttpStatusCode.OK, paginaChiamato.StatusCode);
            var htmlChiamato = await paginaChiamato.Content.ReadAsStringAsync();
            var segna = await client.PostAsync("/Dipendente/Notifiche/SegnaTutteLette", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = TokenAntiforgery(htmlChiamato) }));
            Assert.Equal(HttpStatusCode.Redirect, segna.StatusCode);

            var logout = await client.PostAsync("/Login/Logout", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = TokenAntiforgery(htmlChiamato) }));
            Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await InviaLogin(client, Dipendente)).StatusCode);

            var paginaDipendente = await client.GetStringAsync("/Dipendente/Profilo");
            var annulla = await client.PostAsync("/Dipendente/Notifiche/AnnullaSegnaTutteLette", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = TokenAntiforgery(paginaDipendente) }));
            var esito = WebUtility.HtmlDecode(
                await (await client.GetAsync(Destinazione(annulla))).Content.ReadAsStringAsync());
            Assert.Contains("L'annullamento non è più disponibile.", esito);

            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            Assert.True(db.Notifiche.Single(n => n.Id == idAltro).Letto);
        }

        [Fact]
        public async Task Notifiche_segna_tutte_lette_non_tocca_notifiche_altrui()
        {
            var idMio = AggiungiNotifica(Dipendente, TipoNotifica.NuovoTurno, "Mia notifica");
            var idAltro = AggiungiNotifica(DipendenteAChiamata, TipoNotifica.NuovoTurno, "Altra notifica");
            using var client = await CollegatoSenzaGettone(Dipendente);

            var pagina = await client.GetAsync("/Dipendente/Notifiche");
            Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
            var token = TokenAntiforgery(await pagina.Content.ReadAsStringAsync());

            var segna = await client.PostAsync("/Dipendente/Notifiche/SegnaTutteLette", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
            Assert.Equal(HttpStatusCode.Redirect, segna.StatusCode);

            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            Assert.True(db.Notifiche.Single(n => n.Id == idMio).Letto);
            Assert.False(db.Notifiche.Single(n => n.Id == idAltro).Letto);
        }
    }
}
