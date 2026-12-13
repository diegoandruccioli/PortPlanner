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
    // La regola condivisa degli stati di uno slot per un team (Home, Pianificazione del capogruppo, scheda barca).
    public class StatiSlotTests
    {
        private static readonly Guid Mio = Guid.NewGuid();
        private static readonly Team Altro = new() { Id = Guid.NewGuid(), Nome = "Team Altro" };

        private static AssegnazioneTeam Assegnazione(string chi, OrigineAssegnazione origine = OrigineAssegnazione.Capogruppo) => chi switch
        {
            "mia" => new() { TeamId = Mio, Origine = origine },
            "altrui" => new() { TeamId = Altro.Id, Team = Altro, Origine = origine },
            _ => null
        };

        // Gestita, bloccato, iniziato -> stato, per ogni assegnazione.
        [Theory]
        // Nessuna assegnazione.
        [InlineData("nessuna", false, false, false, StatoSegmento.Vuoto)]
        [InlineData("nessuna", false, true, true, StatoSegmento.Vuoto)]
        [InlineData("nessuna", true, false, false, StatoSegmento.DaScegliere)]
        [InlineData("nessuna", true, false, true, StatoSegmento.Vuoto)]
        [InlineData("nessuna", true, true, false, StatoSegmento.NonLavorativo)]
        [InlineData("nessuna", true, true, true, StatoSegmento.NonLavorativo)]
        // Assegnazione altrui: se ne vede il nome solo sulle barche gestite.
        [InlineData("altrui", false, false, false, StatoSegmento.Vuoto)]
        [InlineData("altrui", false, true, true, StatoSegmento.Vuoto)]
        [InlineData("altrui", true, false, false, StatoSegmento.AltroTeam)]
        [InlineData("altrui", true, false, true, StatoSegmento.AltroTeam)]
        [InlineData("altrui", true, true, false, StatoSegmento.AltroTeam)]
        [InlineData("altrui", true, true, true, StatoSegmento.AltroTeam)]
        // Assegnazione propria scelta dal capogruppo: vince su tutto, anche su barca non gestita e su blocco.
        [InlineData("mia", false, false, false, StatoSegmento.Scelto)]
        [InlineData("mia", false, true, true, StatoSegmento.Scelto)]
        [InlineData("mia", true, false, false, StatoSegmento.Scelto)]
        [InlineData("mia", true, true, true, StatoSegmento.Scelto)]
        // Assegnazione propria imposta dal supervisore.
        [InlineData("imposta", false, false, false, StatoSegmento.Imposto)]
        [InlineData("imposta", false, true, true, StatoSegmento.Imposto)]
        [InlineData("imposta", true, false, false, StatoSegmento.Imposto)]
        [InlineData("imposta", true, true, true, StatoSegmento.Imposto)]
        public void Lo_stato_dello_slot_segue_la_regola(string assegnazione, bool gestita, bool bloccato, bool iniziato, StatoSegmento atteso)
        {
            var turno = assegnazione == "imposta"
                ? Assegnazione("mia", OrigineAssegnazione.Supervisore)
                : Assegnazione(assegnazione);

            var (stato, altroTeam) = PianificazioneService.SegmentoDelTeam(Mio, gestita, turno, bloccato, iniziato);

            Assert.Equal(atteso, stato);
            Assert.Equal(atteso == StatoSegmento.AltroTeam ? "Team Altro" : null, altroTeam);
        }

        [Theory]
        [InlineData(false, false, true)]
        [InlineData(false, true, true)]
        [InlineData(true, false, false)]
        [InlineData(true, true, true)]
        public void Il_gestore_archiviato_conta_solo_se_richiesto(bool archiviato, bool conArchiviati, bool atteso)
        {
            var team = new Team { Id = Mio, Nome = "Team", DataArchiviazione = archiviato ? DateTimeOffset.UnixEpoch : null };
            var barca = new Barca { Gestione = new GestioneBarca { TeamGestoreId = Mio, TeamGestore = team } };

            Assert.Equal(atteso, PianificazioneService.Gestita(barca, Mio, conArchiviati));
        }

        [Fact]
        public void Una_barca_senza_gestore_o_con_un_altro_gestore_non_e_gestita()
        {
            var altro = new Barca { Gestione = new GestioneBarca { TeamGestoreId = Altro.Id, TeamGestore = Altro } };

            Assert.False(PianificazioneService.Gestita(new Barca(), Mio, conArchiviati: true));
            Assert.False(PianificazioneService.Gestita(altro, Mio, conArchiviati: true));
            Assert.False(PianificazioneService.Gestita(new Barca(), Guid.Empty, conArchiviati: true));
        }

        [Fact]
        public void La_barca_del_giorno_include_arrivo_e_partenza_ed_esclude_i_giorni_liberi()
        {
            var data = new DateOnly(2026, 12, 10);
            var prima = new Barca { Nome = "Prima", Arrivo = data.AddDays(-3), Partenza = data };
            var dopo = new Barca { Nome = "Dopo", Arrivo = data.AddDays(2), Partenza = data.AddDays(5) };
            var barche = new[] { prima, dopo };

            Assert.Same(prima, PianificazioneService.BarcaDelGiorno(barche, data.AddDays(-3)));
            Assert.Same(prima, PianificazioneService.BarcaDelGiorno(barche, data));
            Assert.Null(PianificazioneService.BarcaDelGiorno(barche, data.AddDays(1)));
            Assert.Same(dopo, PianificazioneService.BarcaDelGiorno(barche, data.AddDays(2)));
            Assert.Null(PianificazioneService.BarcaDelGiorno(barche, data.AddDays(6)));
            Assert.Null(PianificazioneService.BarcaDelGiorno(Array.Empty<Barca>(), data));
        }

        // Un gestore archiviato: la scheda barca del supervisore lo mostra ancora come gestore, Home e
        // Pianificazione del capogruppo non gli attribuiscono più la barca.
        [Fact]
        public async Task Con_il_gestore_archiviato_la_scheda_barca_lo_conta_e_le_pagine_del_capogruppo_no()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var servizio = new PianificazioneService(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto));
            var oggi = ContestoDiTest.Oggi;
            var istante = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(oggi.ToDateTime(new TimeOnly(9, 30)), RichiesteTempo.FusoOrario), TimeSpan.Zero);

            var gestione = contesto.GestioniBarche.OrderBy(g => g.BarcaId).First(g => g.Barca.Arrivo <= oggi && g.Barca.Partenza >= oggi);
            var barcaId = gestione.BarcaId;
            var teamId = gestione.TeamGestoreId!.Value;

            async Task<(int DaScegliere, bool GestitaHome, bool GestitaPian, int DaScegliereHome)> Leggi()
            {
                var scheda = await servizio.Query(new GestioneBarcaQuery(barcaId, istante));
                var home = await servizio.Query(new HomeCapogruppoQuery { TeamId = teamId, Oggi = oggi, Istante = istante, Giorni = 7 });
                var pian = await servizio.Query(new PianificazioneCapogruppoQuery { TeamId = teamId, Da = oggi, Giorni = 7, Istante = istante });
                return (scheda.SlotDaScegliere,
                    home.Siti.SelectMany(s => s.Barche).Single(b => b.Id == barcaId).GestitaDalTeam,
                    pian.Siti.SelectMany(s => s.Barche).Single(b => b.Id == barcaId).GestitaDalTeam,
                    home.Siti.SelectMany(s => s.Giorni).SelectMany(g => g.Segmenti).Count(s => s.Stato == StatoSegmento.DaScegliere));
            }

            var prima = await Leggi();
            Assert.True(prima.GestitaHome);
            Assert.True(prima.GestitaPian);

            contesto.Team.Single(t => t.Id == teamId).DataArchiviazione = DateTimeOffset.UnixEpoch;
            await contesto.SaveChangesAsync();
            contesto.ChangeTracker.Clear();

            var dopo = await Leggi();
            Assert.False(dopo.GestitaHome);
            Assert.False(dopo.GestitaPian);
            Assert.Equal(0, dopo.DaScegliereHome);
            // La scheda barca continua a mostrare gli slot da scegliere del gestore archiviato.
            Assert.Equal(prima.DaScegliere, dopo.DaScegliere);
        }
    }
}
