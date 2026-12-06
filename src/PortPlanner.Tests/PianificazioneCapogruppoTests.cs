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
    // I dati della Pianificazione del capogruppo: 31 giorni da una data qualsiasi, con la sola programmazione del suo team.
    public class PianificazioneCapogruppoTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private static PortPlannerDbContext ContestoVuoto()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            return new PortPlannerDbContext(options);
        }

        private static PortPlannerDbContext Seed()
        {
            var contesto = ContestoVuoto();
            DataGenerator.Initialize(contesto, Oggi);
            return contesto;
        }

        private static PianificazioneService Servizio(PortPlannerDbContext contesto) =>
            new(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto));

        private static Task<PianificazioneCapogruppoDTO> Pianificazione(PortPlannerDbContext contesto, string team = "Team 2",
            int daOggi = 0, int giorni = 31, int ora = 9, bool anomalie = true) =>
            Pianificazione(contesto, contesto.Team.Single(t => t.Nome == team).Id, Oggi.AddDays(daOggi), giorni, ora, anomalie);

        private static Task<PianificazioneCapogruppoDTO> Pianificazione(PortPlannerDbContext contesto, Guid teamId,
            DateOnly da, int giorni = 31, int ora = 9, bool anomalie = true)
        {
            var locale = Oggi.ToDateTime(new TimeOnly(ora, 30));
            var istante = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(locale, RichiesteTempo.FusoOrario), TimeSpan.Zero);

            return Servizio(contesto).Query(new PianificazioneCapogruppoQuery
            {
                TeamId = teamId, Da = da, Giorni = giorni, Istante = istante, ConAnomalie = anomalie
            });
        }

        private static SitoPianificazioneCapogruppoDTO Sito(PianificazioneCapogruppoDTO p, string nome) => p.Siti.Single(s => s.Nome == nome);

        // I quattro segmenti di un giorno in una riga: S scelto, I imposto, ? da scegliere, X non lavorativo,
        // la sigla del team se è di altri, - vuoto.
        private static string Segmenti(PianificazioneCapogruppoDTO p, string sito, int giorno) =>
            string.Join(" ", Sito(p, sito).Giorni[giorno].Segmenti.Select(s => s.Stato switch
            {
                StatoSegmento.Scelto => "S",
                StatoSegmento.Imposto => "I",
                StatoSegmento.DaScegliere => "?",
                StatoSegmento.NonLavorativo => "X",
                StatoSegmento.AltroTeam => s.AltroTeam.Replace("Team ", "T"),
                _ => "-"
            }));

        [Fact]
        public async Task La_barca_gestita_mostra_gli_stessi_segmenti_della_home()
        {
            using var contesto = Seed();

            var pianificazione = await Pianificazione(contesto);

            Assert.Equal(31, pianificazione.Giorni.Count);
            Assert.Equal("T1 S ? X", Segmenti(pianificazione, "Sito 1", 0));
            Assert.Equal("X T1 T3 X", Segmenti(pianificazione, "Sito 1", 1));
            Assert.Equal("? X I ?", Segmenti(pianificazione, "Sito 1", 2));
            Assert.Equal("X S S ?", Segmenti(pianificazione, "Sito 1", 3));
            Assert.Equal("- - - -", Segmenti(pianificazione, "Sito 1", 4));
            Assert.True(Sito(pianificazione, "Sito 1").Barche.First().GestitaDalTeam);
        }

        [Fact]
        public async Task Sulle_barche_non_gestite_si_vedono_solo_gli_slot_del_team()
        {
            using var contesto = Seed();

            var pianificazione = await Pianificazione(contesto);

            Assert.Equal("- I - -", Segmenti(pianificazione, "Sito 2", 7));
            Assert.Equal("- - I -", Segmenti(pianificazione, "Sito 2", 8));

            foreach (var sito in pianificazione.Siti.Skip(1))
            {
                Assert.All(sito.Barche, b => Assert.False(b.GestitaDalTeam));
                Assert.DoesNotContain(sito.Giorni.SelectMany(g => g.Segmenti), s =>
                    s.Stato is StatoSegmento.AltroTeam or StatoSegmento.DaScegliere or StatoSegmento.NonLavorativo);
            }
        }

        [Fact]
        public async Task Di_un_altro_team_non_esce_niente_oltre_la_sigla()
        {
            using var contesto = Seed();

            var pianificazione = await Pianificazione(contesto);

            var altri = pianificazione.Siti.SelectMany(s => s.Giorni).SelectMany(g => g.Segmenti)
                .Where(s => s.Stato == StatoSegmento.AltroTeam).ToList();

            Assert.NotEmpty(altri);
            Assert.All(altri, s =>
            {
                Assert.StartsWith("Team ", s.AltroTeam);
                Assert.Empty(s.Anomalie);
            });
        }

        [Fact]
        public async Task Il_periodo_puo_partire_dal_passato()
        {
            using var contesto = Seed();

            var pianificazione = await Pianificazione(contesto, daOggi: -31);

            Assert.Equal(Oggi.AddDays(-31), pianificazione.Giorni[0]);
            Assert.Equal(Oggi.AddDays(-1), pianificazione.Giorni[^1]);
            Assert.All(pianificazione.Siti, s => Assert.Empty(s.Barche));
            Assert.All(pianificazione.Siti.SelectMany(s => s.Giorni).SelectMany(g => g.Segmenti),
                s => Assert.Equal(StatoSegmento.Vuoto, s.Stato));
        }

        [Fact]
        public async Task Un_turno_passato_resta_visibile_e_gli_slot_liberi_passati_non_sono_da_scegliere()
        {
            using var contesto = Seed();
            var barca = contesto.Barche.Single(b => b.Nome == "Barca A");
            var team = contesto.Team.Single(t => t.Nome == "Team 2");
            barca.Arrivo = Oggi.AddDays(-5);
            barca.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                Data = Oggi.AddDays(-4), Slot = Slot.Dalle6Alle12, TeamId = team.Id, Origine = OrigineAssegnazione.Capogruppo
            });
            await contesto.SaveChangesAsync();

            var pianificazione = await Pianificazione(contesto, daOggi: -7, giorni: 7);

            // Il quarto giorno prima di oggi è il quarto della finestra (indice 3).
            Assert.Equal("- S - -", Segmenti(pianificazione, "Sito 1", 3));
            Assert.Equal("- - - -", Segmenti(pianificazione, "Sito 1", 4));
        }

        [Fact]
        public async Task Uno_slot_libero_gia_iniziato_non_e_piu_da_scegliere()
        {
            using var contesto = Seed();

            var pianificazione = await Pianificazione(contesto, ora: 12);

            Assert.Equal("T1 S - X", Segmenti(pianificazione, "Sito 1", 0));
        }

        [Fact]
        public async Task Un_team_senza_barche_gestite_non_ha_slot_da_scegliere()
        {
            using var contesto = Seed();

            var senzaBarche = new Team { Nome = "Team 9" };
            contesto.Team.Add(senzaBarche);
            await contesto.SaveChangesAsync();

            var pianificazione = await Pianificazione(contesto, senzaBarche.Id, Oggi);

            Assert.DoesNotContain(pianificazione.Siti.SelectMany(s => s.Giorni).SelectMany(g => g.Segmenti),
                s => s.Stato == StatoSegmento.DaScegliere);
        }

        [Fact]
        public async Task Senza_la_richiesta_le_anomalie_restano_vuote()
        {
            using var contesto = Seed();
            var persona = contesto.Dipendenti.First();
            var team = new Team { Nome = "Team 9" };
            contesto.Siti.Add(new Sito
            {
                Nome = "Sito 9", Ordine = 9,
                Barche =
                {
                    new Barca
                    {
                        Nome = "Barca Z", Arrivo = Oggi, Partenza = Oggi,
                        AssegnazioniTeam =
                        {
                            new AssegnazioneTeam
                            {
                                Data = Oggi, Slot = Slot.Dalle0Alle6, Team = team,
                                Persone = { new AssegnazionePersona { Dipendente = persona, Ruolo = Ruolo.Gruista } }
                            }
                        }
                    }
                }
            });
            await contesto.SaveChangesAsync();

            var pianificazione = await Pianificazione(contesto, team.Id, Oggi, 1, anomalie: false);

            Assert.All(pianificazione.Siti.SelectMany(s => s.Giorni).SelectMany(g => g.Segmenti), s => Assert.Empty(s.Anomalie));
        }

        // Una sola barca, due team: il nostro con una persona a contratto scaduto, l'altro con la stessa anomalia.
        [Fact]
        public async Task Le_anomalie_sono_solo_quelle_del_team_e_non_degli_altri()
        {
            using var contesto = ContestoVuoto();
            var nostro = new Team { Nome = "Team 8" };
            var altro = new Team { Nome = "Team 9" };
            var barca = new Barca
            {
                Nome = "Barca Z", Arrivo = Oggi, Partenza = Oggi,
                Gestione = new GestioneBarca { TeamGestore = nostro }
            };
            barca.AssegnazioniTeam.Add(Turno(nostro, Slot.Dalle0Alle6, Persona("Ada", "Nostra"), OrigineAssegnazione.Capogruppo));
            barca.AssegnazioniTeam.Add(Turno(altro, Slot.Dalle6Alle12, Persona("Bea", "Altrui")));
            contesto.Siti.Add(new Sito { Nome = "Sito 1", Ordine = 1, Barche = { barca } });
            await contesto.SaveChangesAsync();

            var pianificazione = await Pianificazione(contesto, nostro.Id, Oggi, 1);
            var segmenti = Sito(pianificazione, "Sito 1").Giorni[0].Segmenti;

            Assert.Equal(StatoSegmento.Scelto, segmenti[0].Stato);
            Assert.Contains("Contratto scaduto il 16/11 (A. Nostra)", segmenti[0].Anomalie);
            Assert.Equal(StatoSegmento.AltroTeam, segmenti[1].Stato);
            Assert.Equal("Team 9", segmenti[1].AltroTeam);
            Assert.Empty(segmenti[1].Anomalie);
            Assert.DoesNotContain(pianificazione.Siti.SelectMany(s => s.Giorni).SelectMany(g => g.Segmenti)
                .SelectMany(s => s.Anomalie), a => a.Contains("Altrui"));
        }

        [Fact]
        public async Task Un_periodo_senza_giorni_e_un_errore()
        {
            using var contesto = Seed();

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Pianificazione(contesto, giorni: 0));
        }

        private static Dipendente Persona(string nome, string cognome) => new()
        {
            Id = Guid.NewGuid(),
            Utente = new Utente { Nome = nome, Cognome = cognome, Email = $"{cognome.ToLowerInvariant()}@example.it" },
            RuoloPrincipale = Ruolo.Operaio,
            TipoContratto = TipoContratto.AContratto,
            OreSettimanali = 36,
            DataInizioContratto = Oggi.AddYears(-1),
            DataFineContratto = Oggi.AddDays(-1)
        };

        private static AssegnazioneTeam Turno(Team team, Slot slot, Dipendente persona,
            OrigineAssegnazione origine = OrigineAssegnazione.Supervisore) => new()
        {
            Data = Oggi, Slot = slot, Team = team, Origine = origine,
            Persone = { new AssegnazionePersona { Dipendente = persona, Ruolo = Ruolo.Operaio } }
        };
    }
}
