using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Areas.Supervisore;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    // Il modello della pagina Pianificazione: un blocco per sito, quattro righe di slot, una cella per giorno.
    public class PianificazionePaginaTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly Guid BarcaId = Guid.NewGuid();
        private static readonly Guid TeamId = Guid.NewGuid();

        // Due giorni: la barca c'è solo il primo. Lo slot 6 - 12 è quello indicato, gli altri sono vuoti.
        private static PianificazioneViewModel Pagina(SlotGrigliaDTO slot)
        {
            var giorni = new[] { Oggi, Oggi.AddDays(1) };
            var griglia = new GrigliaDTO
            {
                Giorni = giorni.ToList(),
                Siti = new()
                {
                    new SitoGrigliaDTO
                    {
                        Id = Guid.NewGuid(),
                        Nome = "Sito 1",
                        Barche = new() { new BarcaGrigliaDTO { Id = BarcaId, Nome = "Barca A", Arrivo = Oggi, Partenza = Oggi } },
                        Giorni = giorni.Select(data => new GiornoSitoDTO
                        {
                            Data = data,
                            BarcaId = data == Oggi ? BarcaId : null,
                            Slot = Enum.GetValues<Slot>()
                                .Select(s => data == Oggi && s == slot.Slot ? slot : new SlotGrigliaDTO { Slot = s })
                                .ToList()
                        }).ToList()
                    }
                }
            };

            var pagina = new PianificazioneViewModel();
            pagina.SetGriglia(griglia, Oggi, (barca, data) => $"giorno/{barca}/{data:yyyy-MM-dd}", barca => $"barca/{barca}");
            return pagina;
        }

        private static CellaSlotViewModel Cella(SlotGrigliaDTO slot, int giorno = 0) =>
            Pagina(slot).Siti.Single().Righe[(int)slot.Slot].Celle[giorno];

        private static SlotGrigliaDTO Mattina(string team = null, OrigineAssegnazione? origine = null, bool nonLavorativo = false,
            params string[] anomalie) => new()
        {
            Slot = Slot.Dalle6Alle12, TeamId = team == null ? null : TeamId, TeamNome = team, Origine = origine, NonLavorativo = nonLavorativo, Anomalie = anomalie.ToList()
        };

        [Fact]
        public void Ogni_sito_ha_le_quattro_righe_di_slot_e_la_barra_della_barca()
        {
            var sito = Pagina(Mattina()).Siti.Single();

            Assert.Equal(new[] { "0 - 6", "6 - 12", "12 - 18", "18 - 24" }, sito.Righe.Select(r => r.Orario));
            Assert.All(sito.Righe, r => Assert.Equal(2, r.Celle.Count));
            Assert.Equal($"barca/{BarcaId}", Assert.Single(sito.Barre).Url);
        }

        [Fact]
        public void La_cella_con_il_team_ha_sigla_scudo_anomalie_e_si_apre()
        {
            var cella = Cella(Mattina("Team 2", OrigineAssegnazione.Supervisore, anomalie: "Contratto scaduto"));

            Assert.Equal("T2", cella.Team);
            Assert.Equal(TeamId, cella.TeamId);
            Assert.True(cella.DaSupervisore);
            Assert.Equal($"giorno/{BarcaId}/2026-11-17", cella.Url);
            Assert.Equal("Sito 1, Mar 17, 6 - 12, Barca A: Team 2, assegnato dal supervisore, anomalie: Contratto scaduto", cella.Descrizione);
        }

        [Fact]
        public void Il_menu_dei_team_elenca_quelli_con_un_turno()
        {
            var voce = Assert.Single(Pagina(Mattina("Team 2")).Team);
            Assert.Equal((TeamId, "Team 2"), (voce.Id, voce.Nome));
            Assert.Empty(Pagina(Mattina()).Team);
        }

        [Fact]
        public void Due_team_con_lo_stesso_nome_restano_due_voci_del_menu()
        {
            var griglia = new GrigliaDTO
            {
                Giorni = new() { Oggi },
                Siti = new()
                {
                    new SitoGrigliaDTO
                    {
                        Nome = "Sito 1",
                        Barche = new(),
                        Giorni = new()
                        {
                            new GiornoSitoDTO
                            {
                                Data = Oggi,
                                Slot = Enum.GetValues<Slot>()
                                    .Select(s => new SlotGrigliaDTO { Slot = s, TeamId = Guid.NewGuid(), TeamNome = "Team 2" })
                                    .ToList()
                            }
                        }
                    }
                }
            };

            var model = new PianificazioneViewModel();
            model.SetGriglia(griglia, Oggi, (_, _) => "", _ => "");

            Assert.Equal(4, model.Team.Select(v => v.Id).Distinct().Count());
        }

        [Fact]
        public void Il_team_scelto_dal_capogruppo_non_ha_lo_scudo()
        {
            Assert.False(Cella(Mattina("Team 2", OrigineAssegnazione.Capogruppo)).DaSupervisore);
        }

        [Fact]
        public void La_cella_vuota_con_la_barca_si_apre_lo_stesso()
        {
            var cella = Cella(Mattina());

            Assert.Null(cella.Team);
            Assert.NotNull(cella.Url);
            Assert.EndsWith("nessun team", cella.Descrizione);
        }

        [Fact]
        public void Lo_slot_bloccato_si_dice_anche_a_parole()
        {
            var cella = Cella(Mattina(nonLavorativo: true));

            Assert.True(cella.NonLavorativo);
            Assert.EndsWith("non lavorativo", cella.Descrizione);
        }

        [Fact]
        public void Con_il_sito_libero_la_cella_non_si_apre()
        {
            var cella = Cella(Mattina(), giorno: 1);

            Assert.Null(cella.Url);
            Assert.Empty(cella.Anomalie);
        }

        [Theory]
        [InlineData("pianificazione", "Pianificazione")]
        [InlineData(null, "Home")]
        [InlineData("", "Home")]
        [InlineData("https://example.org", "Home")]
        public void Il_link_indietro_torna_alla_griglia_di_partenza(string da, string pagina)
        {
            Assert.Equal(pagina, Provenienza.PaginaDiRitorno(da));
        }

        [Fact]
        public void Il_json_per_la_pagina_non_puo_chiudere_il_tag_script()
        {
            var model = Pagina(Mattina("</script>"));

            Assert.DoesNotContain("</script>", model.ToJson());
        }
    }
}
