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
    // I dati della Home del capogruppo: solo la programmazione del suo team, con quello che resta da scegliere.
    public class HomeCapogruppoTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private static PortPlannerDbContext Seed()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var contesto = new PortPlannerDbContext(options);
            DataGenerator.Initialize(contesto, Oggi);
            return contesto;
        }

        private static Task<HomeCapogruppoDTO> Home(PortPlannerDbContext contesto, int giorno = 0, int ora = 9, int minuti = 30,
            string team = "Team 2", int giorni = 7)
        {
            var data = Oggi.AddDays(giorno);
            var locale = data.ToDateTime(new TimeOnly(ora, minuti));
            var istante = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(locale, RichiesteTempo.FusoOrario), TimeSpan.Zero);

            var servizio = new PianificazioneService(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto));

            return servizio.Query(new HomeCapogruppoQuery
            {
                TeamId = contesto.Team.Single(t => t.Nome == team).Id,
                Oggi = data,
                Istante = istante,
                Giorni = giorni
            });
        }

        private static SitoCapogruppoDTO Sito(HomeCapogruppoDTO home, string nome) => home.Siti.Single(s => s.Nome == nome);

        // I quattro segmenti di un giorno in una riga: S scelto, I imposto, ? da scegliere, X non lavorativo,
        // il nome del team se è di altri, - vuoto.
        private static string Segmenti(HomeCapogruppoDTO home, string sito, int giorno) =>
            string.Join(" ", Sito(home, sito).Giorni[giorno].Segmenti.Select(s => s.Stato switch
            {
                StatoSegmento.Scelto => "S",
                StatoSegmento.Imposto => "I",
                StatoSegmento.DaScegliere => "?",
                StatoSegmento.NonLavorativo => "X",
                StatoSegmento.AltroTeam => s.AltroTeam.Replace("Team ", "T"),
                _ => "-"
            }));

        private static string Dove(TurnoDelTeamDTO turno) => string.Join(", ", turno.Dove.Select(d => $"{d.Barca} {d.Sito}"));

        private static AssegnazioneTeam Assegnazione(PortPlannerDbContext contesto, string barca, int giorno, Slot slot) =>
            contesto.Set<AssegnazioneTeam>().Single(a => a.Barca.Nome == barca && a.Data == Oggi.AddDays(giorno) && a.Slot == slot);

        [Fact]
        public async Task La_barca_gestita_mostra_i_sedici_segmenti_della_bozza()
        {
            using var contesto = Seed();

            var home = await Home(contesto);

            Assert.Equal("T1 S ? X", Segmenti(home, "Sito 1", 0));
            Assert.Equal("X T1 T3 X", Segmenti(home, "Sito 1", 1));
            Assert.Equal("? X I ?", Segmenti(home, "Sito 1", 2));
            Assert.Equal("X S S ?", Segmenti(home, "Sito 1", 3));
            Assert.Equal("- - - -", Segmenti(home, "Sito 1", 4));
            Assert.True(Sito(home, "Sito 1").Barche.Single().GestitaDalTeam);
            Assert.False(Sito(home, "Sito 1").Attenuata);
        }

        [Fact]
        public async Task Riquadri_e_vista_live_del_seed()
        {
            using var contesto = Seed();

            var home = await Home(contesto);

            var daPianificare = Assert.Single(home.DaPianificare);
            Assert.Equal(("Barca A", "Sito 1", 4), (daPianificare.Barca, daPianificare.Sito, daPianificare.SlotDaScegliere));
            Assert.Equal((Oggi, Slot.Dalle6Alle12), (home.AdessoInTurno.Data, home.AdessoInTurno.Slot));
            Assert.Equal("Barca A Sito 1", Dove(home.AdessoInTurno));
            Assert.Equal((Oggi.AddDays(2), Slot.Dalle12Alle18), (home.ProssimoTurno.Data, home.ProssimoTurno.Slot));
            Assert.Equal("Barca A Sito 1", Dove(home.ProssimoTurno));
            Assert.Equal(new[] { true, false, false, false }, home.Siti.Select(s => s.TeamAlLavoroAdesso));
        }

        [Fact]
        public async Task Le_barche_non_gestite_non_dicono_niente_degli_altri_team()
        {
            using var contesto = Seed();

            var home = await Home(contesto);

            foreach (var sito in home.Siti.Skip(1))
            {
                Assert.True(sito.Attenuata);
                Assert.All(sito.Barche, b => Assert.False(b.GestitaDalTeam));
                Assert.All(sito.Giorni.SelectMany(g => g.Segmenti), s =>
                {
                    Assert.Equal(StatoSegmento.Vuoto, s.Stato);
                    Assert.Null(s.AltroTeam);
                });
            }
            Assert.NotEmpty(Sito(home, "Sito 2").Barche);
        }

        [Fact]
        public async Task Su_una_barca_non_gestita_si_vedono_solo_gli_slot_del_team()
        {
            using var contesto = Seed();

            var home = await Home(contesto, giorni: 10);

            Assert.Equal("- I - -", Segmenti(home, "Sito 2", 7));
            Assert.Equal("- - I -", Segmenti(home, "Sito 2", 8));
            Assert.Equal("- - - -", Segmenti(home, "Sito 2", 9));
            Assert.False(Sito(home, "Sito 2").Attenuata);
        }

        [Fact]
        public async Task Uno_slot_libero_gia_iniziato_non_e_piu_da_scegliere()
        {
            using var contesto = Seed();

            var home = await Home(contesto, ora: 12, minuti: 0);

            Assert.Equal("T1 S - X", Segmenti(home, "Sito 1", 0));
            Assert.Equal(3, Assert.Single(home.DaPianificare).SlotDaScegliere);
            Assert.Null(home.AdessoInTurno);
        }

        [Fact]
        public async Task Un_turno_vale_da_quando_inizia_fino_a_prima_della_fine()
        {
            using var contesto = Seed();

            var inizio = await Home(contesto, giorno: 2, ora: 12, minuti: 0);
            var fine = await Home(contesto, giorno: 2, ora: 18, minuti: 0);

            Assert.Equal(Slot.Dalle12Alle18, inizio.AdessoInTurno.Slot);
            Assert.Equal((Oggi.AddDays(3), Slot.Dalle6Alle12), (inizio.ProssimoTurno.Data, inizio.ProssimoTurno.Slot));
            Assert.Null(fine.AdessoInTurno);
        }

        [Fact]
        public async Task A_cavallo_di_mezzanotte_si_passa_allo_slot_del_giorno_dopo()
        {
            using var contesto = Seed();
            Assegnazione(contesto, "Barca B", 1, Slot.Dalle18Alle24).TeamId = contesto.Team.Single(t => t.Nome == "Team 2").Id;
            Assegnazione(contesto, "Barca B", 2, Slot.Dalle0Alle6).TeamId = contesto.Team.Single(t => t.Nome == "Team 2").Id;
            await contesto.SaveChangesAsync();

            var prima = await Home(contesto, giorno: 1, ora: 23, minuti: 59);
            var dopo = await Home(contesto, giorno: 2, ora: 0, minuti: 0);

            Assert.Equal((Oggi.AddDays(1), Slot.Dalle18Alle24), (prima.AdessoInTurno.Data, prima.AdessoInTurno.Slot));
            Assert.Equal((Oggi.AddDays(2), Slot.Dalle0Alle6), (prima.ProssimoTurno.Data, prima.ProssimoTurno.Slot));
            Assert.Equal((Oggi.AddDays(2), Slot.Dalle0Alle6), (dopo.AdessoInTurno.Data, dopo.AdessoInTurno.Slot));
        }

        [Fact]
        public async Task L_assegnazione_vince_sul_blocco()
        {
            using var contesto = Seed();
            var barca = contesto.Set<Barca>().Single(b => b.Nome == "Barca A");
            contesto.Set<SlotNonLavorativo>().Add(new SlotNonLavorativo { BarcaId = barca.Id, Data = Oggi.AddDays(2), Slot = Slot.Dalle12Alle18 });
            await contesto.SaveChangesAsync();

            var home = await Home(contesto);

            Assert.Equal("? X I ?", Segmenti(home, "Sito 1", 2));
        }

        [Fact]
        public async Task Lo_stesso_slot_su_due_siti_li_elenca_entrambi()
        {
            using var contesto = Seed();
            Assegnazione(contesto, "Barca B", 0, Slot.Dalle6Alle12).TeamId = contesto.Team.Single(t => t.Nome == "Team 2").Id;
            await contesto.SaveChangesAsync();

            var home = await Home(contesto);

            Assert.Equal("Barca A Sito 1, Barca B Sito 2", Dove(home.AdessoInTurno));
            Assert.Equal(new[] { true, true, false, false }, home.Siti.Select(s => s.TeamAlLavoroAdesso));
        }

        [Fact]
        public async Task Ogni_barca_gestita_ha_la_sua_voce_in_ordine_di_arrivo_anche_oltre_la_finestra()
        {
            using var contesto = Seed();
            var barcaD = contesto.Set<Barca>().Include(b => b.Gestione).Single(b => b.Nome == "Barca D");
            barcaD.Gestione.TeamGestoreId = contesto.Team.Single(t => t.Nome == "Team 2").Id;
            await contesto.SaveChangesAsync();

            var home = await Home(contesto);

            // Barca D resta quattro giorni: 16 slot meno i tre già assegnati.
            Assert.Equal(new[] { ("Barca A", 4), ("Barca D", 13) },
                home.DaPianificare.Select(d => (d.Barca, d.SlotDaScegliere)));
        }

        [Fact]
        public async Task Senza_turni_e_senza_barche_gestite_i_riquadri_sono_vuoti()
        {
            using var contesto = Seed();

            var home = await Home(contesto, giorno: 60);

            Assert.Null(home.AdessoInTurno);
            Assert.Null(home.ProssimoTurno);
            Assert.Empty(home.DaPianificare);
            Assert.All(home.Siti, s => Assert.True(s.Attenuata));
        }

        [Fact]
        public async Task Un_team_archiviato_non_gestisce_piu_barche()
        {
            using var contesto = Seed();
            contesto.Team.Single(t => t.Nome == "Team 2").DataArchiviazione = DateTimeOffset.UnixEpoch;
            await contesto.SaveChangesAsync();

            var home = await Home(contesto);

            Assert.Empty(home.DaPianificare);
            Assert.All(home.Siti.SelectMany(s => s.Barche), b => Assert.False(b.GestitaDalTeam));
        }

        [Fact]
        public async Task La_finestra_deve_avere_almeno_un_giorno()
        {
            using var contesto = Seed();

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Home(contesto, giorni: 0));
        }
    }
}
