using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Tests
{
    public class LiveSitoTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;

        private static Task<LiveSitoDTO> Live(PortPlannerDbContext db, int sito, int ora, int minuti = 0, Guid? team = null) =>
            ServiziDiTest.Pianificazione(db).Query(new LiveSitoQuery
            {
                SitoId = db.Siti.Single(s => s.Ordine == sito).Id,
                Data = Oggi,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddHours(ora).AddMinutes(minuti),
                TeamCheConsulta = team
            });

        [Theory]
        [InlineData(0, 0, Slot.Dalle0Alle6)]
        [InlineData(5, 59, Slot.Dalle0Alle6)]
        [InlineData(6, 0, Slot.Dalle6Alle12)]
        [InlineData(11, 59, Slot.Dalle6Alle12)]
        [InlineData(12, 0, Slot.Dalle12Alle18)]
        [InlineData(17, 59, Slot.Dalle12Alle18)]
        [InlineData(18, 0, Slot.Dalle18Alle24)]
        [InlineData(23, 59, Slot.Dalle18Alle24)]
        public async Task I_confini_delle_fasce_valgono_nel_fuso_del_porto(int ora, int minuti, Slot atteso)
        {
            using var db = ContestoDiTest.ConSeed();
            var live = await Live(db, 3, ora, minuti);

            Assert.Equal(atteso, live.Slot);
            Assert.Equal(new TimeOnly(ora, minuti), TimeOnly.FromDateTime(live.OraLocale.DateTime));
        }

        [Fact]
        public async Task Il_turno_corrente_riporta_team_persone_per_ruolo_e_anomalie_della_20()
        {
            using var db = ContestoDiTest.ConSeed();
            var live = await Live(db, 1, 9, 30);
            var dettaglio = await ServiziDiTest.Pianificazione(db).Query(new DettaglioGiornoQuery
            {
                BarcaId = live.BarcaId.Value, Data = Oggi, Istante = live.OraLocale
            });

            Assert.Equal("Sito 1", live.Sito);
            Assert.Equal("Barca A", live.Barca);
            Assert.False(live.NonLavorativo);
            Assert.Null(live.Prossimo);
            Assert.Equal("Team 2", live.Turno.Team.Nome);
            Assert.Equal("Anna Conti", live.Turno.Team.Capogruppo);
            Assert.Equal(OrigineAssegnazione.Capogruppo, live.Turno.Origine);
            Assert.Collection(live.Turno.Persone,
                p => Assert.Equal(("Anna Conti", Ruolo.Gruista), (p.Nome, p.Ruolo)),
                p => Assert.Equal(("Giorgio Neri", Ruolo.Muletista), (p.Nome, p.Ruolo)),
                p => Assert.Equal(("Sara Fontana", Ruolo.Operaio), (p.Nome, p.Ruolo)));
            Assert.Contains(live.Turno.Persone[1].Anomalie, a => a.StartsWith("Patente muletto scaduta"));
            Assert.Contains(live.Turno.Anomalie, a => a.EndsWith("(G. Neri)"));
            Assert.Equal(dettaglio.Slot[(int)live.Slot].Turno.Anomalie, live.Turno.Anomalie);
        }

        [Theory]
        [InlineData(1, 12, false, 1, Slot.Dalle6Alle12, "Team 1")]
        [InlineData(1, 18, true, 1, Slot.Dalle6Alle12, "Team 1")]
        [InlineData(2, 0, true, 0, Slot.Dalle6Alle12, "Team 4")]
        public async Task Lo_slot_vuoto_riporta_il_prossimo_turno_della_stessa_barca(
            int sito, int ora, bool nonLavorativo, int giorniDopo, Slot slot, string team)
        {
            using var db = ContestoDiTest.ConSeed();
            var live = await Live(db, sito, ora);

            Assert.NotNull(live.Barca);
            Assert.Null(live.Turno);
            Assert.Equal(nonLavorativo, live.NonLavorativo);
            Assert.Equal((Oggi.AddDays(giorniDopo), slot, team),
                (live.Prossimo.Data, live.Prossimo.Slot, live.Prossimo.Team));
        }

        [Fact]
        public async Task Il_prossimo_turno_non_viene_cercato_sulle_altre_barche_dello_stesso_sito()
        {
            using var db = ContestoDiTest.ConSeed();
            var barca = db.Barche.Single(b => b.Nome == "Barca A");
            var nuova = new Barca
            {
                Nome = "Altra barca", SitoId = barca.SitoId, Arrivo = barca.Partenza.AddDays(1), Partenza = barca.Partenza.AddDays(1)
            };
            db.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                Barca = nuova, Data = nuova.Arrivo, Slot = Slot.Dalle0Alle6,
                TeamId = db.Team.Single(t => t.Nome == "Team 1").Id
            });
            db.SaveChanges();
            var live = await ServiziDiTest.Pianificazione(db).Query(new LiveSitoQuery
            {
                SitoId = barca.SitoId,
                Data = barca.Partenza,
                Istante = RichiesteTempo.InizioSlot(barca.Partenza, Slot.Dalle18Alle24)
            });
            Assert.Equal("Barca A", live.Barca);
            Assert.Null(live.Turno);
            Assert.Null(live.Prossimo);
        }

        [Fact]
        public async Task Un_sito_libero_ha_solo_sito_e_fascia_corrente()
        {
            using var db = ContestoDiTest.ConSeed();
            var live = await Live(db, 3, 9);

            Assert.Equal("Sito 3", live.Sito);
            Assert.Null(live.BarcaId);
            Assert.Null(live.Barca);
            Assert.Null(live.Turno);
            Assert.Null(live.Prossimo);
        }

        [Fact]
        public async Task Un_sito_inesistente_non_ha_dati()
        {
            using var db = ContestoDiTest.ConSeed();
            Assert.Null(await ServiziDiTest.Pianificazione(db).Query(new LiveSitoQuery
            {
                SitoId = Guid.NewGuid(),
                Data = Oggi,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle6Alle12)
            }));
        }

        [Theory]
        [InlineData(null, true, true)]
        [InlineData("Team 1", false, true)]
        [InlineData("Team 2", true, false)]
        public async Task Le_anomalie_di_patente_e_competenza_seguono_il_team_del_lavoratore(
            string team, bool vedePatente, bool vedeCompetenza)
        {
            using var db = ContestoDiTest.ConSeed();
            var turno = db.AssegnazioniTeam.Single(a =>
                a.Barca.Nome == "Barca A" && a.Data == Oggi && a.Slot == Slot.Dalle6Alle12);
            var longo = db.Dipendenti.Single(d => d.Utente.Cognome == "Longo");
            db.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                AssegnazioneTeamId = turno.Id, DipendenteId = longo.Id, Ruolo = Ruolo.Gruista
            });
            db.SaveChanges();
            var teamId = team == null ? (Guid?)null : db.Team.Single(t => t.Nome == team).Id;

            var live = await Live(db, 1, 9, team: teamId);
            const string patente = "Patente muletto scaduta";
            const string competenza = "Assegnato come gruista senza competenza né patente gru";
            var anomalieNeri = live.Turno.Persone.Single(p => p.Nome == "Giorgio Neri").Anomalie;
            var anomalieLongo = live.Turno.Persone.Single(p => p.Nome == "Davide Longo").Anomalie;

            Assert.Equal(vedePatente, anomalieNeri.Any(a => a.StartsWith(patente)));
            Assert.Equal(vedeCompetenza, anomalieLongo.Contains(competenza));
            Assert.Equal(vedePatente, live.Turno.Anomalie.Any(a => a.StartsWith(patente) && a.EndsWith("(G. Neri)")));
            Assert.Equal(vedeCompetenza, live.Turno.Anomalie.Contains($"{competenza} (D. Longo)"));
        }

        [Fact]
        public async Task Il_capogruppo_vede_solo_l_effetto_sul_turno_dell_assenza_di_un_lavoratore_esterno()
        {
            using var db = ContestoDiTest.ConSeed();
            var neri = db.Dipendenti.Single(d => d.Utente.Cognome == "Neri");
            db.Assenze.Add(new Assenza
            {
                DipendenteId = neri.Id, Tipo = TipoAssenza.Malattia, Stato = StatoAssenza.Approvata, Dal = Oggi, Al = Oggi
            });
            db.SaveChanges();
            var altroTeam = db.Team.Single(t => t.Id != neri.TeamId && t.Nome == "Team 1").Id;

            var supervisore = await Live(db, 1, 9);
            var capogruppoDelTeam = await Live(db, 1, 9, team: neri.TeamId);
            var capogruppo = await Live(db, 1, 9, team: altroTeam);

            Assert.Contains(supervisore.Turno.Anomalie, a => a.Contains("In malattia"));
            Assert.Contains(capogruppoDelTeam.Turno.Anomalie, a => a.Contains("In malattia"));
            Assert.Contains("Assente · turno scoperto (G. Neri)", capogruppo.Turno.Anomalie);
            Assert.DoesNotContain(capogruppo.Turno.Anomalie, a => a.Contains("In malattia"));
            Assert.Equal("Assente · turno scoperto", Assert.Single(
                capogruppo.Turno.Persone.Single(p => p.Id == neri.Id).Anomalie));
        }
    }
}
