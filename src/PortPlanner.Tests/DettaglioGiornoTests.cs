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
    // La pagina 2.0: slot di un giorno, team assegnabili e anomalie.
    public class DettaglioGiornoTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private static PortPlannerDbContext ContestoConSeed()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var contesto = new PortPlannerDbContext(options);
            DataGenerator.Initialize(contesto, Oggi);
            return contesto;
        }

        private static Task<DettaglioGiornoDTO> Dettaglio(PortPlannerDbContext contesto, string barca, int daOggi) =>
            new PianificazioneService(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto)).Query(new DettaglioGiornoQuery
            {
                BarcaId = contesto.Barche.Single(b => b.Nome == barca).Id,
                Data = Oggi.AddDays(daOggi)
            });

        [Fact]
        public async Task La_barca_A_di_oggi_ha_quattro_slot_con_team_origine_e_blocco()
        {
            using var contesto = ContestoConSeed();

            var dettaglio = await Dettaglio(contesto, "Barca A", 0);

            Assert.Equal("Sito 1", dettaglio.SitoNome);
            Assert.Equal("Team 2", dettaglio.TeamGestoreNome);
            Assert.Equal(new[] { "Team 1", "Team 2", null, null }, dettaglio.Slot.Select(s => s.Turno?.Team.Nome));
            Assert.Equal(OrigineAssegnazione.Supervisore, dettaglio.Slot[0].Turno.Origine);
            Assert.Equal(OrigineAssegnazione.Capogruppo, dettaglio.Slot[1].Turno.Origine);
            Assert.Equal(new[] { false, false, false, true }, dettaglio.Slot.Select(s => s.NonLavorativo));
            Assert.Equal(new[] { "Team 1", "Team 2", "Team 3", "Team 4", "Team 5" }, dettaglio.Team.Select(t => t.Nome));
        }

        [Fact]
        public async Task Le_anomalie_dello_slot_dicono_patente_scaduta_o_mancante_e_chi()
        {
            using var contesto = ContestoConSeed();

            var dettaglio = await Dettaglio(contesto, "Barca A", 0);

            Assert.Contains("Assegnato come gruista senza patente gru (C. Fiore)", dettaglio.Slot[0].Turno.Anomalie);
            Assert.Contains(dettaglio.Slot[1].Turno.Anomalie, a => a.StartsWith("Patente muletto scaduta il ") && a.EndsWith("(G. Neri)"));
            Assert.True(dettaglio.Slot[1].Turno.Persone.Single(p => p.Nome == "Giorgio Neri").HaAnomalia);
        }

        [Fact]
        public async Task Chi_e_nel_turno_ed_e_assente_si_vede_come_turno_scoperto()
        {
            using var contesto = ContestoConSeed();
            var neri = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Neri").Id;
            contesto.Assenze.Add(new Assenza
            {
                DipendenteId = neri, Tipo = TipoAssenza.Malattia, Stato = StatoAssenza.Approvata, Dal = Oggi, Al = Oggi
            });
            contesto.SaveChanges();

            var turno = (await Dettaglio(contesto, "Barca A", 0)).Slot[1].Turno;

            Assert.Contains("In malattia 17 nov · turno scoperto (G. Neri)", turno.Anomalie);
            Assert.Contains("In malattia 17 nov · turno scoperto", turno.Persone.Single(p => p.Nome == "Giorgio Neri").Anomalie);
        }

        [Fact]
        public async Task I_vincoli_contrattuali_si_vedono_sul_turno_e_sulla_persona()
        {
            using var contesto = ContestoConSeed();
            var turno = contesto.AssegnazioniTeam.Single(a => a.Barca.Nome == "Barca A" && a.Data == Oggi && a.Slot == Slot.Dalle6Alle12);
            var neri = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Neri").Id;
            // Un secondo turno attaccato al primo: 12 ore di fila.
            var dopo = new AssegnazioneTeam { BarcaId = turno.BarcaId, TeamId = turno.TeamId, Data = Oggi, Slot = Slot.Dalle12Alle18 };
            dopo.Persone.Add(new AssegnazionePersona { DipendenteId = neri, Ruolo = Ruolo.Muletista });
            contesto.AssegnazioniTeam.Add(dopo);
            contesto.SaveChanges();

            var slot = (await Dettaglio(contesto, "Barca A", 0)).Slot[(int)Slot.Dalle6Alle12].Turno;

            Assert.Contains(slot.Anomalie, a => a.StartsWith("12 h di lavoro consecutive") && a.EndsWith("(G. Neri)"));
            Assert.Contains(slot.Persone.Single(p => p.Nome == "Giorgio Neri").Anomalie, a => a.StartsWith("12 h di lavoro consecutive"));
        }

        [Theory]
        [InlineData(0, null)]
        [InlineData(1, "Contratto scaduto il 17/11")]
        public void Il_contratto_scade_dal_giorno_dopo_la_fine(int giorniDopoLaFine, string testo)
        {
            var dipendente = new Dipendente { DataInizioContratto = Oggi.AddYears(-1), DataFineContratto = Oggi };

            var anomalie = dipendente.AnomalieAnagraficheAl(Oggi.AddDays(giorniDopoLaFine));

            Assert.Equal(testo, anomalie.SingleOrDefault());
        }

        [Fact]
        public void Il_contratto_non_iniziato_e_una_anomalia()
        {
            var dipendente = new Dipendente { DataInizioContratto = Oggi.AddDays(1) };

            Assert.Equal("Contratto non ancora iniziato: parte il 18/11", Assert.Single(dipendente.AnomalieAnagraficheAl(Oggi)));
        }

        [Fact]
        public async Task Lo_stesso_team_nello_stesso_slot_su_un_altro_sito_viene_indicato()
        {
            using var contesto = ContestoConSeed();
            contesto.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                BarcaId = contesto.Barche.Single(b => b.Nome == "Barca B").Id,
                Data = Oggi,
                Slot = Slot.Dalle0Alle6,
                TeamId = contesto.Team.Single(t => t.Nome == "Team 1").Id
            });
            contesto.SaveChanges();

            var dettaglio = await Dettaglio(contesto, "Barca A", 0);

            Assert.Equal(new[] { "Sito 2" }, dettaglio.Slot[0].Turno.AltriSiti);
            Assert.Empty(dettaglio.Slot[1].Turno.AltriSiti);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(4)]
        public async Task Fuori_dai_giorni_della_barca_non_c_e_dettaglio(int daOggi)
        {
            using var contesto = ContestoConSeed();

            Assert.Null(await Dettaglio(contesto, "Barca A", daOggi));
        }

        [Fact]
        public async Task Una_barca_inesistente_non_ha_dettaglio()
        {
            using var contesto = ContestoConSeed();
            var query = new DettaglioGiornoQuery { BarcaId = Guid.NewGuid(), Data = Oggi };

            Assert.Null(await new PianificazioneService(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto)).Query(query));
        }
    }
}
