using System.Net;
using System.Text.RegularExpressions;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Web.Areas;
using PortPlanner.Web.Areas.Supervisore;

namespace PortPlanner.Tests
{
    public class PaginazioneTests : AppWebDiTest
    {
        private const string Supervisore = "mario.rossi@portplanner.it";
        private const string Capogruppo = "anna.conti@portplanner.it";

        [Fact]
        public void Senza_OrderBy_si_pagina_lo_stesso()
        {
            var pagina = Enumerable.Range(1, 30).AsQueryable()
                .ApplyPaging(new Paging { Page = 2, PageSize = 10 });

            Assert.Equal(Enumerable.Range(11, 10), pagina);
        }

        [Fact]
        public void Valori_non_ammessi_dall_indirizzo_tornano_ai_predefiniti()
        {
            var modello = new UtentiIndexViewModel { OrderBy = "Inventato", Page = 0, PageSize = -1 };

            var qry = modello.ToElencoDipendentiQuery(ContestoDiTest.Oggi, null);

            Assert.Equal(nameof(DipendenteElencoDTO.Cognome), qry.Paging.OrderBy);
            Assert.Equal(1, qry.Paging.Page);
            Assert.Equal(25, qry.Paging.PageSize);
        }

        [Theory]
        [InlineData("/Supervisore/Utenti")]
        [InlineData("/Supervisore/Ore")]
        public async Task Un_indirizzo_con_valori_non_ammessi_mostra_la_pagina(string indirizzo)
        {
            using var client = await Collegato(Supervisore);

            var risposta = await client.GetAsync($"{indirizzo}?OrderBy=Inventato&Page=0&PageSize=0");

            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
        }

        [Fact]
        public async Task I_link_di_pagina_tengono_filtri_e_ordinamento()
        {
            using var client = await Collegato(Supervisore);

            var html = await Leggi(client,
                "/Supervisore/Utenti?TipoContratto=AContratto&OrderBy=TeamNome&OrderByDescending=true&PageSize=15");

            var successiva = Regex.Match(html, "href=\"([^\"]*[?&]Page=2[^\"]*)\"").Groups[1].Value;
            Assert.Contains("TipoContratto=AContratto", successiva);
            Assert.Contains("OrderBy=TeamNome", successiva);
            Assert.Contains("OrderByDescending=True", successiva);
            Assert.Contains("PageSize=15", successiva);
            Assert.DoesNotContain("System.", successiva);
            // Un indirizzo dentro "javascript:" verrebbe decodificato: un apostrofo nella ricerca romperebbe il link.
            Assert.DoesNotContain("href=\"javascript:", html);
        }

        [Fact]
        public async Task Il_capogruppo_non_allarga_il_perimetro_dall_indirizzo()
        {
            using var client = await Collegato(Capogruppo);
            var propria = await Leggi(client, "/Capogruppo/Utenti");

            var forzata = await Leggi(client,
                $"/Capogruppo/Utenti?SolaLettura=false&TeamFiltro={Guid.NewGuid()}&PageSize=100");

            Assert.Equal(Righe(propria), Righe(forzata));
            Assert.DoesNotContain("Nuovo lavoratore", forzata);
            Assert.DoesNotContain("/Supervisore/", forzata);
        }

        private static int Righe(string html) => Regex.Matches(html, "class=\"stretched-link\"").Count;

        private static async Task<string> Leggi(HttpClient client, string url) =>
            WebUtility.HtmlDecode(await client.GetStringAsync(url));
    }
}
