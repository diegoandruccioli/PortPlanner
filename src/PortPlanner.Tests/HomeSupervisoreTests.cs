using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Areas;
using PortPlanner.Web.Areas.Supervisore;

namespace PortPlanner.Tests
{
    // Come la griglia del servizio diventa la Home del supervisore: card della Vista Live, barre, celle e collegamenti.
    public class HomeSupervisoreTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly Guid SitoId = Guid.NewGuid();
        private static readonly Guid BarcaId = Guid.NewGuid();

        // Un sito con la barca nei giorni indicati e, per ognuno, il numero di team. Null = sito libero quel giorno.
        private static IndexViewModel Home(params int?[] teamPerGiorno)
        {
            var model = new IndexViewModel();
            model.SetGriglia(Griglia(teamPerGiorno), Oggi,
                (barca, data) => $"giorno/{barca}/{data:yyyy-MM-dd}",
                barca => $"barca/{barca}",
                sito => $"sito/{sito}");
            return model;
        }

        private static GrigliaDTO Griglia(int?[] teamPerGiorno)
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

            return griglia;
        }

        [Fact]
        public void Le_colonne_hanno_sigla_e_numero_e_la_prima_e_oggi()
        {
            var colonne = Home(null, null).Griglia.Colonne;

            Assert.Equal(new[] { "Mar 17", "Mer 18" }, colonne.Select(c => c.Etichetta));
            Assert.Equal(new[] { true, false }, colonne.Select(c => c.Oggi));
        }

        [Fact]
        public void La_barra_va_dal_primo_all_ultimo_giorno_della_barca_nella_finestra()
        {
            var barra = Assert.Single(Home(null, 1, 2, null).Griglia.Righe.Single().Barre);

            Assert.Equal("Barca A", barra.Etichetta);
            Assert.Equal(1, barra.Inizio);
            Assert.Equal(2, barra.Durata);
            Assert.Equal($"barca/{BarcaId}", barra.Url);
        }

        [Fact]
        public void La_cella_con_team_e_evidenziata_e_porta_al_dettaglio_del_giorno()
        {
            var cella = Home(2).Griglia.Righe.Single().Celle.Single();

            Assert.True(cella.Evidenziata);
            Assert.Equal(2, cella.NumeroTeam);
            Assert.Equal($"giorno/{BarcaId}/2026-11-17", cella.Url);
            Assert.Equal("Sito 1, Mar 17, Barca A: 2 team", cella.Descrizione);
        }

        [Theory]
        [InlineData(new string[0], null)]
        [InlineData(new[] { "Team 2" }, "Capogruppo assente: Team 2")]
        [InlineData(new[] { "Team 1", "Team 2" }, "Capogruppo assente: Team 1, Team 2")]
        public void La_nota_del_capogruppo_assente_nomina_i_team_e_non_cambia_il_resto_della_cella(string[] team, string nota)
        {
            var griglia = Griglia(new int?[] { 2 });
            griglia.Siti.Single().Giorni.Single().TeamCapogruppoAssente = team.ToList();
            var model = new IndexViewModel();
            model.SetGriglia(griglia, Oggi, (barca, data) => $"giorno/{barca}/{data:yyyy-MM-dd}", barca => $"barca/{barca}", sito => $"sito/{sito}");

            var cella = model.Griglia.Righe.Single().Celle.Single();

            Assert.Equal(nota, cella.CapogruppoAssente);
            Assert.Equal($"giorno/{BarcaId}/2026-11-17", cella.Url);
            Assert.Equal("Sito 1, Mar 17, Barca A: 2 team", cella.Descrizione);
        }

        [Fact]
        public void La_cella_con_la_barca_ma_senza_team_resta_bianca_e_cliccabile()
        {
            var cella = Home(0).Griglia.Righe.Single().Celle.Single();

            Assert.False(cella.Evidenziata);
            Assert.NotNull(cella.Url);
            Assert.Equal("Sito 1, Mar 17, Barca A: nessun team", cella.Descrizione);
        }

        [Fact]
        public void La_cella_senza_barca_non_e_cliccabile()
        {
            var cella = Home(new int?[] { null }).Griglia.Righe.Single().Celle.Single();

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

        // I 31 giorni servono alla Pianificazione: colonne e barre restano provate qui.
        [Fact]
        public void A_31_giorni_ci_sono_tutte_le_colonne_e_la_barra_e_intera()
        {
            var griglia = Griglia(Trentuno(13, 18));

            Assert.Equal(31, GrigliaViewModel.Colonne(griglia, Oggi).Count);
            var barra = Assert.Single(GrigliaViewModel.Barre(griglia.Siti.Single(), barca => $"barca/{barca}"));
            Assert.Equal((13, 6), (barra.Inizio, barra.Durata));
            Assert.Equal("17 nov – 17 dic", GrigliaViewModel.Periodo(griglia));
        }

        [Fact]
        public void L_intestazione_stretta_ha_numero_e_sigla_con_il_mese_il_primo()
        {
            // Da martedì 17 novembre: il 1° dicembre è la quindicesima colonna.
            var colonne = GrigliaViewModel.Colonne(Griglia(Trentuno(0, 30)), Oggi);

            Assert.Equal((17, "Oggi"), (colonne[0].Numero, colonne[0].Sigla));
            Assert.Equal((18, "Mer"), (colonne[1].Numero, colonne[1].Sigla));
            Assert.Equal((1, "DIC"), (colonne[14].Numero, colonne[14].Sigla));
        }

        [Fact]
        public void Il_periodo_va_dal_primo_all_ultimo_giorno()
        {
            Assert.Equal("17 nov – 23 nov", Home(new int?[7]).Griglia.Periodo);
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
            model.Griglia.Righe.Single().Nome = "</script>";

            Assert.DoesNotContain("</script>", model.ToJson());
        }
    }
}
