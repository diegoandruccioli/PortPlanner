using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Mvc.Testing;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web;
using PortPlanner.Web.Areas.Capogruppo;

namespace PortPlanner.Tests
{
    // Quello che la Home del capogruppo mette a video: griglia, riquadri e collegamenti.
    public sealed class HomeCapogruppoPaginaTests : IDisposable
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private readonly WebApplicationFactory<Program> _fabbrica = new();
        private readonly WebApplicationFactory<Program> _app;

        // Un database tutto suo: due app avviate insieme su quello predefinito possono seminarlo due volte.
        public HomeCapogruppoPaginaTests()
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

        private static readonly IndirizziHome Indirizzi = new(
            sito => $"sito/{sito}",
            barca => $"barca/{barca}",
            (barca, data, slot) => $"slot/{barca}/{data:yyyy-MM-dd}/{slot}");

        private static readonly Guid Gestita = Guid.NewGuid();
        private static readonly Guid DiAltri = Guid.NewGuid();

        private static List<SegmentoDTO> Quattro(params StatoSegmento[] stati) => stati
            .Select((stato, i) => new SegmentoDTO((Slot)i, stato, stato == StatoSegmento.AltroTeam ? "Team 3" : null))
            .ToList();

        // Due siti: sul primo la barca gestita, sul secondo una di altri senza slot del team.
        private static HomeCapogruppoDTO Home(params DaPianificareDTO[] daPianificare)
        {
            SitoCapogruppoDTO Sito(string nome, Guid barca, bool gestita, List<SegmentoDTO> segmenti) => new()
            {
                Id = Guid.NewGuid(),
                Nome = nome,
                Attenuata = !gestita,
                TeamAlLavoroAdesso = gestita,
                Barche = new() { new BarcaCapogruppoDTO(barca, gestita ? "Barca A" : "Barca B", Oggi, Oggi, gestita) },
                Giorni = new() { new GiornoCapogruppoDTO { Data = Oggi, BarcaId = barca, Segmenti = segmenti } }
            };

            return new HomeCapogruppoDTO
            {
                Giorni = new() { Oggi },
                Siti = new()
                {
                    Sito("Sito 1", Gestita, true, Quattro(StatoSegmento.AltroTeam, StatoSegmento.Scelto,
                        StatoSegmento.DaScegliere, StatoSegmento.NonLavorativo)),
                    Sito("Sito 2", DiAltri, false, Quattro(StatoSegmento.Vuoto, StatoSegmento.Vuoto,
                        StatoSegmento.Vuoto, StatoSegmento.Vuoto))
                },
                DaPianificare = daPianificare.ToList()
            };
        }

        private static CellaCapogruppoViewModel Cella(IndexViewModel pagina, int sito) =>
            (CellaCapogruppoViewModel)pagina.Griglia.Righe[sito].Celle[0];

        [Fact]
        public void Solo_la_barca_gestita_si_apre_e_le_altre_sono_grigie()
        {
            var pagina = IndexViewModel.Crea(Home(), Indirizzi);

            var gestita = (BarraCapogruppoViewModel)pagina.Griglia.Righe[0].Barre.Single();
            var altra = (BarraCapogruppoViewModel)pagina.Griglia.Righe[1].Barre.Single();

            Assert.Equal(("Barca A · Gestisci tu", $"barca/{Gestita}", false), (gestita.Etichetta, gestita.Url, gestita.Secondaria));
            Assert.Equal(("Barca B", (string)null, true), (altra.Etichetta, altra.Url, altra.Secondaria));
            Assert.Empty(Cella(pagina, 1).Segmenti);
        }

        [Fact]
        public void Ogni_segmento_apre_la_sua_pagina_e_ha_un_testo()
        {
            var pagina = IndexViewModel.Crea(Home(), Indirizzi);

            var segmenti = Cella(pagina, 0).Segmenti;

            Assert.Equal(new[] { null, $"slot/{Gestita}/2026-11-17/Dalle6Alle12", $"barca/{Gestita}", null }, segmenti.Select(s => s.Url));
            Assert.Equal("T3", segmenti[0].Sigla);
            Assert.Equal("Sito 1, Barca A, Mar 17, 0 – 6: occupato dal Team 3", segmenti[0].Descrizione);
            Assert.Equal("1 slot · 1 da scegliere", Cella(pagina, 0).Riepilogo);
        }

        [Fact]
        public void Senza_turni_i_riquadri_restano_vuoti()
        {
            var pagina = IndexViewModel.Crea(Home(), Indirizzi);

            Assert.Null(pagina.ProssimoTurno);
            Assert.Null(pagina.AdessoInTurno);
            Assert.Empty(pagina.DaPianificare);
        }

        [Fact]
        public void I_riquadri_elencano_tutti_i_siti_dello_slot_e_una_riga_per_barca()
        {
            var home = Home(new DaPianificareDTO(Gestita, "Barca A", "Sito 1", Oggi, 4));
            home.ProssimoTurno = new TurnoDelTeamDTO
            {
                Data = Oggi.AddDays(2),
                Slot = Slot.Dalle12Alle18,
                Dove = new() { new(Guid.NewGuid(), "Sito 1", Gestita, "Barca A"), new(Guid.NewGuid(), "Sito 2", DiAltri, "Barca B") }
            };

            var pagina = IndexViewModel.Crea(home, Indirizzi);

            Assert.Equal("Gio 19 nov · 12 – 18 · Barca A · Sito 1, Barca B · Sito 2", pagina.ProssimoTurno);
            Assert.Equal(new DaPianificareViewModel("Barca A · 4 slot da scegliere", $"barca/{Gestita}"), pagina.DaPianificare.Single());
        }

        [Fact]
        public async Task La_home_di_anna_conti_mostra_riquadri_e_griglia()
        {
            using var client = await Collegato("anna.conti@portplanner.it");

            var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Capogruppo/Home"));

            Assert.Contains("Prossimo turno del tuo team", html);
            Assert.Contains("Da pianificare", html);
            Assert.Contains("Programmazione del tuo team", html);
            Assert.Contains("Barca A · Gestisci tu", html.Replace("\\u00b7", "·"));
            Assert.Contains("model.prossimoTurno", html);
            Assert.Contains("model.adessoInTurno", html);
            Assert.Contains("model.daPianificare", html);
            Assert.DoesNotContain("v-pre", html);
            Assert.Contains("/Areas/Capogruppo/Home/Index.js", html);
            using var seed = JsonDocument.Parse(Regex.Match(html,
                "<script type=\"application/json\" id=\"Seed_JSON\">\\s*(.*?)\\s*</script>",
                RegexOptions.Singleline).Groups[1].Value);
            Assert.Contains("Barca A", seed.RootElement.GetProperty("prossimoTurno").GetString());
            Assert.True(seed.RootElement.TryGetProperty("adessoInTurno", out _));
            Assert.Contains(seed.RootElement.GetProperty("daPianificare").EnumerateArray(),
                barca => barca.GetProperty("testo").GetString().Contains("Barca A")
                    && barca.GetProperty("testo").GetString().Contains("slot da scegliere")
                    && !string.IsNullOrEmpty(barca.GetProperty("url").GetString()));
            Assert.Contains("Barca A · Gestisci tu", seed.RootElement.GetProperty("griglia").ToString());
        }

        [Theory]
        // La Live richiede un sito esistente. La 3.0 e la 2.1 richiedono una barca esistente.
        [InlineData("/Capogruppo/LiveSito?sitoId=00000000-0000-0000-0000-000000000001", HttpStatusCode.NotFound)]
        [InlineData("/Capogruppo/GestioneBarca?barcaId=00000000-0000-0000-0000-000000000001", HttpStatusCode.NotFound)]
        [InlineData("/Capogruppo/GestioneSlot?barcaId=00000000-0000-0000-0000-000000000001&data=2026-11-17&slot=1", HttpStatusCode.NotFound)]
        public async Task Le_pagine_raggiunte_dalla_home_sono_solo_del_capogruppo(string pagina, HttpStatusCode perIlCapogruppo)
        {
            using var capogruppo = await Collegato("anna.conti@portplanner.it");
            using var dipendente = await Collegato("sara.fontana@portplanner.it");

            Assert.Equal(perIlCapogruppo, (await capogruppo.GetAsync(pagina)).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await dipendente.GetAsync(pagina)).StatusCode);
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
