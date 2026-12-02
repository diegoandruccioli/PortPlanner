using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Tests
{
    // La griglia sito per giorno delle Home: quale barca c'è, quanti team lavorano e cosa succede slot per slot.
    public class GrigliaTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private static PortPlannerDbContext ContestoVuoto()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            return new PortPlannerDbContext(options);
        }

        private static async Task<GrigliaDTO> GrigliaDelSeed(int giorni, int daOggi = 0)
        {
            using var contesto = ContestoVuoto();
            DataGenerator.Initialize(contesto, Oggi);

            return await Servizio(contesto).Query(new GrigliaQuery { Da = Oggi.AddDays(daOggi), Giorni = giorni });
        }

        private static PianificazioneService Servizio(PortPlannerDbContext contesto) =>
            new(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto));

        private static SitoGrigliaDTO Sito(GrigliaDTO griglia, string nome) => griglia.Siti.Single(s => s.Nome == nome);

        // Il nome della barca presente in ogni giorno del sito, vuoto se il sito è libero.
        private static string[] BarchePerGiorno(SitoGrigliaDTO sito) =>
            sito.Giorni.Select(g => sito.Barche.SingleOrDefault(b => b.Id == g.BarcaId)?.Nome ?? "").ToArray();

        private static int[] TeamPerGiorno(SitoGrigliaDTO sito) => sito.Giorni.Select(g => g.NumeroTeam).ToArray();

        [Fact]
        public async Task La_finestra_ha_i_giorni_richiesti_e_i_quattro_siti_in_ordine()
        {
            var griglia = await GrigliaDelSeed(7);

            Assert.Equal(Enumerable.Range(0, 7).Select(i => Oggi.AddDays(i)), griglia.Giorni);
            Assert.Equal(new[] { "Sito 1", "Sito 2", "Sito 3", "Sito 4" }, griglia.Siti.Select(s => s.Nome));
            Assert.All(griglia.Siti, s => Assert.Equal(griglia.Giorni, s.Giorni.Select(g => g.Data)));
        }

        // Il seed ha quattro siti, ma la griglia ne deve reggere di più.
        [Fact]
        public async Task Con_piu_di_quattro_siti_c_e_una_riga_per_ognuno_in_ordine()
        {
            using var contesto = ContestoVuoto();
            DataGenerator.Initialize(contesto, Oggi);
            contesto.Siti.AddRange(new Sito { Nome = "Sito 6", Ordine = 6 }, new Sito { Nome = "Sito 5", Ordine = 5 });
            await contesto.SaveChangesAsync();

            var griglia = await Servizio(contesto).Query(new GrigliaQuery { Da = Oggi, Giorni = 7 });

            Assert.Equal(new[] { "Sito 1", "Sito 2", "Sito 3", "Sito 4", "Sito 5", "Sito 6" }, griglia.Siti.Select(s => s.Nome));
            Assert.All(griglia.Siti, s => Assert.Equal(7, s.Giorni.Count));
        }

        [Fact]
        public async Task Oggi_le_barche_sono_sui_siti_1_e_2_e_gli_altri_due_sono_liberi()
        {
            var griglia = await GrigliaDelSeed(7);

            Assert.Equal(new[] { "Barca A", "Barca B", "", "" }, griglia.Siti.Select(s => BarchePerGiorno(s)[0]));
        }

        [Fact]
        public async Task La_barca_occupa_il_sito_dall_arrivo_alla_partenza_compresi()
        {
            var griglia = await GrigliaDelSeed(7);

            Assert.Equal(new[] { "Barca A", "Barca A", "Barca A", "Barca A", "", "", "" }, BarchePerGiorno(Sito(griglia, "Sito 1")));
            Assert.Equal(new[] { "", "", "", "Barca C", "Barca C", "Barca C", "Barca C" }, BarchePerGiorno(Sito(griglia, "Sito 4")));
        }

        [Fact]
        public async Task Lo_stesso_team_in_due_slot_dello_stesso_giorno_conta_una_volta()
        {
            var griglia = await GrigliaDelSeed(7);

            // Venerdì sulla Barca A il Team 2 lavora in due slot: resta "1 team".
            Assert.Equal(new[] { 2, 2, 1, 1, 0, 0, 0 }, TeamPerGiorno(Sito(griglia, "Sito 1")));
            Assert.Equal(new[] { 1, 2, 1, 1, 1, 0, 0 }, TeamPerGiorno(Sito(griglia, "Sito 2")));
        }

        [Fact]
        public async Task A_31_giorni_ci_sono_anche_le_barche_che_arrivano_piu_avanti()
        {
            var griglia = await GrigliaDelSeed(31);

            Assert.Equal(31, griglia.Giorni.Count);
            Assert.Contains(Sito(griglia, "Sito 3").Barche, b => b.Nome == "Barca E");
            Assert.Equal(new[] { "Barca B", "Barca D" }, Sito(griglia, "Sito 2").Barche.Select(b => b.Nome));
        }

        [Fact]
        public async Task Un_giorno_con_la_barca_ma_senza_team_resta_con_la_barca_e_zero_team()
        {
            var griglia = await GrigliaDelSeed(31);

            // L'ultimo giorno della Barca D non ha turni.
            var giorno = Sito(griglia, "Sito 2").Giorni[10];

            Assert.NotNull(giorno.BarcaId);
            Assert.Equal(0, giorno.NumeroTeam);
        }

        [Fact]
        public async Task Una_barca_arrivata_prima_della_finestra_tiene_le_sue_date_vere()
        {
            var griglia = await GrigliaDelSeed(2, daOggi: 2);

            var barca = Assert.Single(Sito(griglia, "Sito 1").Barche);
            Assert.Equal(Oggi, barca.Arrivo);
            Assert.Equal(Oggi.AddDays(3), barca.Partenza);
            Assert.Equal(new[] { "Barca A", "Barca A" }, BarchePerGiorno(Sito(griglia, "Sito 1")));
        }

        [Fact]
        public async Task Una_barca_fuori_dalla_finestra_non_compare()
        {
            var griglia = await GrigliaDelSeed(7);

            Assert.DoesNotContain(griglia.Siti.SelectMany(s => s.Barche), b => b.Nome == "Barca D" || b.Nome == "Barca E");
        }

        [Fact]
        public async Task Ogni_giorno_ha_i_quattro_slot_con_team_origine_e_blocchi()
        {
            var griglia = await GrigliaDelSeed(7);

            var slot = Sito(griglia, "Sito 1").Giorni[0].Slot;

            Assert.Equal(Enum.GetValues<Slot>(), slot.Select(s => s.Slot));
            Assert.Equal(new[] { "Team 1", "Team 2", null, null }, slot.Select(s => s.TeamNome));
            Assert.Equal(new OrigineAssegnazione?[] { OrigineAssegnazione.Supervisore, OrigineAssegnazione.Capogruppo, null, null }, slot.Select(s => s.Origine));
            Assert.Equal(new[] { false, false, false, true }, slot.Select(s => s.NonLavorativo));
        }

        [Fact]
        public async Task La_barca_riporta_il_team_che_la_gestisce_se_c_e()
        {
            var griglia = await GrigliaDelSeed(7);

            Assert.NotNull(Sito(griglia, "Sito 1").Barche.Single().TeamGestoreId);
            Assert.Null(Sito(griglia, "Sito 4").Barche.Single().TeamGestoreId);
        }

        [Fact]
        public async Task Il_team_inserito_in_uno_slot_bloccato_si_vede_e_il_blocco_resta()
        {
            using var contesto = ContestoVuoto();
            var team = new Team { Nome = "Team 9" };
            var barca = new Barca { Nome = "Barca Z", Arrivo = Oggi, Partenza = Oggi };
            barca.SlotNonLavorativi.Add(new SlotNonLavorativo { Data = Oggi, Slot = Slot.Dalle6Alle12 });
            barca.AssegnazioniTeam.Add(new AssegnazioneTeam { Data = Oggi, Slot = Slot.Dalle6Alle12, Team = team, Origine = OrigineAssegnazione.Supervisore });
            contesto.Siti.Add(new Sito { Nome = "Sito 1", Ordine = 1, Barche = { barca } });
            await contesto.SaveChangesAsync();

            var griglia = await new PianificazioneService(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto)).Query(new GrigliaQuery { Da = Oggi, Giorni = 1 });

            var slot = griglia.Siti.Single().Giorni.Single().Slot[(int)Slot.Dalle6Alle12];
            Assert.Equal("Team 9", slot.TeamNome);
            Assert.True(slot.NonLavorativo);
        }
    }
}
