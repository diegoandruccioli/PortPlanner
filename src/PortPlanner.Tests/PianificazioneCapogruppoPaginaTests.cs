using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web;
using PortPlanner.Web.Areas.Capogruppo;

namespace PortPlanner.Tests
{
    // Quello che la Pianificazione del capogruppo mette a video: celle, collegamenti, periodo e ritorno dalle pagine di dettaglio.
    public sealed class PianificazioneCapogruppoPaginaTests : IDisposable
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;

        // Un database tutto suo: due app avviate insieme su quello predefinito possono seminarlo due volte.
        public PianificazioneCapogruppoPaginaTests()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            _app = _fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(options);
            }));
        }

        public void Dispose()
        {
            _app.Dispose();
            _fabbrica.Dispose();
        }

        private static readonly IndirizziPianificazione Indirizzi = new(
            (barca, data, slot) => $"slot/{barca}/{data:yyyy-MM-dd}/{slot}",
            barca => $"barca/{barca}",
            data => $"periodo/{data:yyyy-MM-dd}");

        private static readonly Guid Gestita = Guid.NewGuid();
        private static readonly Guid DiAltri = Guid.NewGuid();

        private static SegmentoPianificazioneDTO Segmento(Slot slot, StatoSegmento stato, string altroTeam = null, params string[] anomalie) =>
            new(slot, stato, altroTeam, anomalie.ToList());

        // Due siti con un solo giorno: sul primo la barca gestita con quattro stati diversi, sul secondo una di altri,
        // con uno slot del team imposto dal supervisore e gli altri vuoti.
        private static PianificazioneCapogruppoDTO Pianificazione()
        {
            SitoPianificazioneCapogruppoDTO Sito(string nome, Guid barca, bool gestita, params SegmentoPianificazioneDTO[] segmenti) => new()
            {
                Id = Guid.NewGuid(),
                Nome = nome,
                Barche = new() { new BarcaCapogruppoDTO(barca, gestita ? "Barca A" : "Barca B", Oggi, Oggi, gestita) },
                Giorni = new() { new GiornoPianificazioneCapogruppoDTO { Data = Oggi, BarcaId = barca, Segmenti = segmenti.ToList() } }
            };

            return new PianificazioneCapogruppoDTO
            {
                Giorni = new() { Oggi },
                Siti = new()
                {
                    Sito("Sito 1", Gestita, true,
                        Segmento(Slot.Dalle0Alle6, StatoSegmento.AltroTeam, "Team 3"),
                        Segmento(Slot.Dalle6Alle12, StatoSegmento.Scelto, null, "Contratto scaduto il 16/11 (A. Prova)"),
                        Segmento(Slot.Dalle12Alle18, StatoSegmento.DaScegliere),
                        Segmento(Slot.Dalle18Alle24, StatoSegmento.NonLavorativo)),
                    Sito("Sito 2", DiAltri, false,
                        Segmento(Slot.Dalle0Alle6, StatoSegmento.Vuoto),
                        Segmento(Slot.Dalle6Alle12, StatoSegmento.Imposto),
                        Segmento(Slot.Dalle12Alle18, StatoSegmento.Vuoto),
                        Segmento(Slot.Dalle18Alle24, StatoSegmento.Vuoto))
                }
            };
        }

        private static CellaPianificazioneViewModel Cella(PianificazioneViewModel pagina, int sito, Slot slot) =>
            (CellaPianificazioneViewModel)pagina.Siti[sito].Righe[(int)slot].Celle[0];

        private static PianificazioneViewModel Pagina(DateOnly? oggi = null) =>
            PianificazioneViewModel.Crea(Pianificazione(), oggi ?? Oggi, "Team 2", Indirizzi);

        [Fact]
        public void Le_celle_hanno_lo_stato_e_il_collegamento_giusti()
        {
            var pagina = Pagina();

            var altro = Cella(pagina, 0, Slot.Dalle0Alle6);
            Assert.Equal(("altro-team", "T3", null), (altro.Stato, altro.Team, altro.Url));

            var scelto = Cella(pagina, 0, Slot.Dalle6Alle12);
            Assert.Equal(("scelto", "T2", $"slot/{Gestita}/2026-11-17/Dalle6Alle12"), (scelto.Stato, scelto.Team, scelto.Url));
            Assert.False(scelto.DaSupervisore);
            Assert.Equal("Contratto scaduto il 16/11 (A. Prova)", Assert.Single(scelto.Anomalie));

            var daScegliere = Cella(pagina, 0, Slot.Dalle12Alle18);
            Assert.Equal(("da-scegliere", $"barca/{Gestita}"), (daScegliere.Stato, daScegliere.Url));

            var bloccato = Cella(pagina, 0, Slot.Dalle18Alle24);
            Assert.Equal("non-lavorativo", bloccato.Stato);
            Assert.True(bloccato.NonLavorativo);
            Assert.Null(bloccato.Url);
        }

        [Fact]
        public void Lo_slot_imposto_su_una_barca_di_altri_si_apre_e_ha_lo_scudo()
        {
            var imposto = Cella(Pagina(), 1, Slot.Dalle6Alle12);

            Assert.Equal(("imposto", "T2", true), (imposto.Stato, imposto.Team, imposto.DaSupervisore));
            Assert.Equal($"slot/{DiAltri}/2026-11-17/Dalle6Alle12", imposto.Url);
        }

        [Fact]
        public void Il_resto_e_vuoto_e_non_cliccabile()
        {
            var vuoto = Cella(Pagina(), 1, Slot.Dalle0Alle6);

            Assert.Equal("vuoto", vuoto.Stato);
            Assert.Null(vuoto.Url);
            Assert.Null(vuoto.Team);
        }

        [Fact]
        public void Solo_la_barca_gestita_si_apre_e_le_altre_sono_grigie()
        {
            var pagina = Pagina();

            var gestita = Assert.IsType<BarraCapogruppoViewModel>(Assert.Single(pagina.Siti[0].Barre));
            Assert.Equal("Barca A · Gestisci tu", gestita.Etichetta);
            Assert.Equal($"barca/{Gestita}", gestita.Url);
            Assert.False(gestita.Secondaria);

            var altrui = Assert.IsType<BarraCapogruppoViewModel>(Assert.Single(pagina.Siti[1].Barre));
            Assert.Equal("Barca B", altrui.Etichetta);
            Assert.Null(altrui.Url);
            Assert.True(altrui.Secondaria);
        }

        [Fact]
        public void Le_descrizioni_dicono_lo_stato_a_chi_non_vede_i_colori()
        {
            var pagina = Pagina();

            Assert.Equal("Sito 1, Mar 17, 0 - 6, Barca A: occupato dal Team 3", Cella(pagina, 0, Slot.Dalle0Alle6).Descrizione);
            Assert.Contains("lavori, scelto da te, anomalie: Contratto scaduto", Cella(pagina, 0, Slot.Dalle6Alle12).Descrizione);
            Assert.EndsWith("da scegliere", Cella(pagina, 0, Slot.Dalle12Alle18).Descrizione);
            Assert.EndsWith("non lavori", Cella(pagina, 0, Slot.Dalle18Alle24).Descrizione);
            Assert.EndsWith("imposto dal supervisore", Cella(pagina, 1, Slot.Dalle6Alle12).Descrizione);
        }

        [Fact]
        public void Un_sito_libero_non_ha_celle_cliccabili()
        {
            var dati = Pianificazione();
            dati.Giorni.Add(Oggi.AddDays(1));
            foreach (var sito in dati.Siti)
            {
                sito.Giorni.Add(new GiornoPianificazioneCapogruppoDTO { Data = Oggi.AddDays(1), BarcaId = null, Segmenti = new() });
            }

            var cella = (CellaPianificazioneViewModel)PianificazioneViewModel.Crea(dati, Oggi, "Team 2", Indirizzi)
                .Siti[0].Righe[0].Celle[1];

            Assert.Equal("vuoto", cella.Stato);
            Assert.Null(cella.Url);
            Assert.EndsWith("sito libero", cella.Descrizione);
        }

        [Fact]
        public void Le_frecce_spostano_il_periodo_di_31_giorni_e_oggi_compare_solo_altrove()
        {
            var qui = Pagina();
            Assert.Equal("periodo/2026-10-17", qui.Precedente);
            Assert.Equal("periodo/2026-12-18", qui.Successivo);
            Assert.Null(qui.Oggi);

            var altrove = Pagina(oggi: Oggi.AddDays(10));
            Assert.Equal("periodo/2026-11-27", altrove.Oggi);
        }

        [Theory]
        [InlineData("2026-10-17", "2026-10-17")]
        [InlineData(null, "2026-11-17")]
        [InlineData("", "2026-11-17")]
        [InlineData("ieri", "2026-11-17")]
        [InlineData("2026-13-45", "2026-11-17")]
        [InlineData("17/10/2026", "2026-11-17")]
        [InlineData("0001-01-01", "2026-11-17")]
        [InlineData("9999-12-31", "2026-11-17")]
        public void Un_primo_giorno_non_valido_riparte_da_oggi(string dal, string atteso)
        {
            Assert.Equal(DateOnly.Parse(atteso), PianificazioneViewModel.Inizio(dal, Oggi));
        }

        [Fact]
        public async Task La_pianificazione_di_anna_conti_mostra_griglia_e_periodo()
        {
            using var client = await Collegato("anna.conti@portplanner.it");

            var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Capogruppo/Pianificazione"));

            Assert.Contains("pp-pianificazione", html);
            Assert.Contains("Precedente", html);
            Assert.Contains("Successivo", html);
            Assert.DoesNotContain("In sviluppo", html);
            Assert.Contains("Barca A · Gestisci tu", html.Replace("\\u00b7", "·"));
            Assert.Contains("da=pianificazione", html);
        }

        [Fact]
        public async Task Un_periodo_passato_si_apre_e_un_valore_scritto_male_riparte_da_oggi()
        {
            using var client = await Collegato("anna.conti@portplanner.it");

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Capogruppo/Pianificazione?dal=2026-01-01")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Capogruppo/Pianificazione?dal=boh")).StatusCode);
        }

        [Fact]
        public async Task La_pianificazione_e_solo_del_capogruppo()
        {
            using var dipendente = await Collegato("sara.fontana@portplanner.it");

            Assert.Equal(HttpStatusCode.Redirect, (await dipendente.GetAsync("/Capogruppo/Pianificazione")).StatusCode);
        }

        [Fact]
        public async Task Le_pagine_di_dettaglio_tornano_alla_griglia_da_cui_si_arriva()
        {
            using var client = await Collegato("anna.conti@portplanner.it");
            using var scope = _app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var barca = await db.Barche.Where(b => b.Nome == "Barca A").Select(b => b.Id).SingleAsync();

            var dallaHome = WebUtility.HtmlDecode(await client.GetStringAsync($"/Capogruppo/GestioneBarca?barcaId={barca}"));
            var dallaPianificazione = WebUtility.HtmlDecode(
                await client.GetStringAsync($"/Capogruppo/GestioneBarca?barcaId={barca}&da=pianificazione&dal=2026-10-01"));
            var valoreStrano = WebUtility.HtmlDecode(
                await client.GetStringAsync($"/Capogruppo/GestioneBarca?barcaId={barca}&da=https://esempio.it&dal=boh"));

            const string chiudi = "aria-label=\"Chiudi gestione barca\" href=";
            Assert.Contains($"{chiudi}\"/Capogruppo\"", dallaHome);
            Assert.Contains($"{chiudi}\"/Capogruppo/Pianificazione?dal=2026-10-01\"", dallaPianificazione);
            Assert.Contains($"{chiudi}\"/Capogruppo\"", valoreStrano);
            Assert.DoesNotContain("esempio.it", valoreStrano);
        }

        private async Task<HttpClient> Collegato(string email)
        {
            var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            using var risposta = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = DataGenerator.PasswordDiProva,
            }));
            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            return client;
        }
    }
}
