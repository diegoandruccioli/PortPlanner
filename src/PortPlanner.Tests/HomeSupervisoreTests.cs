using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Areas;
using PortPlanner.Web.Areas.Supervisore;

namespace PortPlanner.Tests
{
    // Come la griglia del servizio diventa la Home del supervisore: card della Vista Live, barre, celle e collegamenti.
    public class HomeSupervisoreTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);
        private static readonly Guid SitoId = Guid.NewGuid();
        private static readonly Guid BarcaId = Guid.NewGuid();

        // Un sito con la barca nei giorni indicati e, per ognuno, il numero di team. Null = sito libero quel giorno.
        private static IndexViewModel Home(params int?[] teamPerGiorno)
        {
            var giorni = Enumerable.Range(0, teamPerGiorno.Length).Select(i => Oggi.AddDays(i)).ToList();
            var griglia = new GrigliaDTO
            {
                Giorni = giorni,
                Siti = new()
                {
                    new SitoGrigliaDTO
                    {
                        Id = SitoId,
                        Nome = "Sito 1",
                        Barche = new() { new BarcaGrigliaDTO { Id = BarcaId, Nome = "Barca A" } },
                        Giorni = giorni.Select((data, i) => new GiornoSitoDTO
                        {
                            Data = data,
                            BarcaId = teamPerGiorno[i] == null ? null : BarcaId,
                            NumeroTeam = teamPerGiorno[i] ?? 0,
                        }).ToList(),
                    },
                },
            };

            var model = new IndexViewModel();
            model.SetGriglia(griglia, Oggi,
                (barca, data) => $"giorno/{barca}/{data:yyyy-MM-dd}",
                barca => $"barca/{barca}",
                sito => $"sito/{sito}");
            return model;
        }

        [Fact]
        public void Le_colonne_hanno_sigla_e_numero_e_la_prima_e_oggi()
        {
            var colonne = Home(null, null).Settimana.Colonne;

            Assert.Equal(new[] { "Mar 17", "Mer 18" }, colonne.Select(c => c.Etichetta));
            Assert.Equal(new[] { true, false }, colonne.Select(c => c.Oggi));
        }

        [Fact]
        public void La_barra_va_dal_primo_all_ultimo_giorno_della_barca_nella_finestra()
        {
            var barra = Assert.Single(Home(null, 1, 2, null).Settimana.Righe.Single().Barre);

            Assert.Equal("Barca A", barra.Etichetta);
            Assert.Equal(1, barra.Inizio);
            Assert.Equal(2, barra.Durata);
            Assert.Equal($"barca/{BarcaId}", barra.Url);
        }

        [Fact]
        public void La_cella_con_team_e_evidenziata_e_porta_al_dettaglio_del_giorno()
        {
            var cella = Home(2).Settimana.Righe.Single().Celle.Single();

            Assert.True(cella.Evidenziata);
            Assert.Equal(2, cella.NumeroTeam);
            Assert.Equal($"giorno/{BarcaId}/2026-11-17", cella.Url);
            Assert.Equal("Sito 1, Mar 17, Barca A: 2 team", cella.Descrizione);
        }

        [Fact]
        public void La_cella_con_la_barca_ma_senza_team_resta_bianca_e_cliccabile()
        {
            var cella = Home(0).Settimana.Righe.Single().Celle.Single();

            Assert.False(cella.Evidenziata);
            Assert.NotNull(cella.Url);
            Assert.Equal("Sito 1, Mar 17, Barca A: nessun team", cella.Descrizione);
        }

        [Fact]
        public void La_cella_senza_barca_non_e_cliccabile()
        {
            var cella = Home(new int?[] { null }).Settimana.Righe.Single().Celle.Single();

            Assert.Null(cella.Url);
            Assert.False(cella.Evidenziata);
        }

        [Theory]
        [InlineData(1, "Barca A")]
        [InlineData(null, null)]
        public void La_vista_live_mostra_la_barca_di_oggi_e_anche_il_sito_libero_si_apre(int? teamOggi, string barca)
        {
            var card = Assert.Single(Home(teamOggi, 1).SitiAdesso);

            Assert.Equal("Sito 1", card.Sito);
            Assert.Equal(barca, card.Barca);
            Assert.Equal($"sito/{SitoId}", card.Url);
        }

        // Trentun giorni con la barca nell'intervallo indicato, un team al giorno.
        private static int?[] Trentuno(int dal, int al) =>
            Enumerable.Range(0, 31).Select(i => i >= dal && i <= al ? 1 : (int?)null).ToArray();

        [Fact]
        public void Ci_sono_la_griglia_di_7_giorni_e_quella_di_31()
        {
            var home = Home(Trentuno(0, 30));

            Assert.Equal(7, home.Settimana.Colonne.Count);
            Assert.Equal(7, home.Settimana.Righe.Single().Celle.Count);
            Assert.Equal(31, home.Mese.Colonne.Count);
            Assert.Equal(31, home.Mese.Righe.Single().Celle.Count);
        }

        [Fact]
        public void A_7_giorni_la_barra_si_ferma_al_bordo_e_a_31_e_intera()
        {
            var home = Home(Trentuno(5, 10));

            var corta = Assert.Single(home.Settimana.Righe.Single().Barre);
            var intera = Assert.Single(home.Mese.Righe.Single().Barre);
            Assert.Equal((5, 2), (corta.Inizio, corta.Durata));
            Assert.Equal((5, 6), (intera.Inizio, intera.Durata));
        }

        [Fact]
        public void Una_barca_che_arriva_dopo_il_settimo_giorno_compare_solo_a_31()
        {
            var home = Home(Trentuno(13, 18));

            Assert.Empty(home.Settimana.Righe.Single().Barre);
            Assert.Single(home.Mese.Righe.Single().Barre);
        }

        [Fact]
        public void L_intestazione_stretta_ha_numero_e_sigla_con_il_mese_il_primo()
        {
            // Da martedì 17 novembre: il 1° dicembre è la quindicesima colonna.
            var colonne = Home(Trentuno(0, 30)).Mese.Colonne;

            Assert.Equal((17, "Oggi"), (colonne[0].Numero, colonne[0].Sigla));
            Assert.Equal((18, "Mer"), (colonne[1].Numero, colonne[1].Sigla));
            Assert.Equal((1, "DIC"), (colonne[14].Numero, colonne[14].Sigla));
        }

        [Fact]
        public void Il_periodo_va_dal_primo_all_ultimo_giorno()
        {
            var home = Home(Trentuno(0, 30));

            Assert.Equal("17 nov – 23 nov", home.Settimana.Periodo);
            Assert.Equal("17 nov – 17 dic", home.Mese.Periodo);
        }

        [Fact]
        public void Se_oggi_e_il_primo_del_mese_la_sigla_resta_Oggi()
        {
            var primo = new DateOnly(2026, 12, 1);
            var colonna = GrigliaViewModel.Colonne(new GrigliaDTO { Giorni = new() { primo } }, primo).Single();

            Assert.Equal("Oggi", colonna.Sigla);
        }

        [Fact]
        public void Il_json_per_la_pagina_non_puo_chiudere_il_tag_script()
        {
            var model = Home(1);
            model.Mese.Righe.Single().Nome = "</script>";

            Assert.DoesNotContain("</script>", model.ToJson());
        }
    }
}
