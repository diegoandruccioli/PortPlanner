using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Areas.Supervisore;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    public class OreSupervisoreTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateOnly Lunedi = new(2026, 11, 16);
        private static readonly DateTimeOffset Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle6Alle12);

        private static OreController Controller(PortPlannerDbContext db)
        {
            var validazione = ServiziDiTest.Validazione(db);
            return new(ServiziDiTest.Anagrafica(db), validazione, ServiziDiTest.Assenze(db),
                ServiziDiTest.Turni(db), ServiziDiTest.Pianificazione(db));
        }

        [Fact]
        public async Task Il_mese_segue_oggi_solo_nella_settimana_corrente()
        {
            using var db = ContestoDiTest.ConSeed();
            var oggi = Orologio.Oggi;
            var lunedi = oggi.InizioSettimana();
            var controller = Controller(db);

            var corrente = await controller.Index(new OreIndexViewModel { Ricerca = "Pini", Settimana = oggi.PerIndirizzo() });
            var paginaCorrente = Assert.IsType<OreIndexViewModel>(Assert.IsType<ViewResult>(corrente).Model);
            Assert.Equal(oggi, paginaCorrente.DataRiferimento);
            Assert.Equal(lunedi, paginaCorrente.Lunedi);

            var dataPassata = oggi.AddDays(-14);
            var lunediPassato = dataPassata.AddDays(-(((int)dataPassata.DayOfWeek + 6) % 7));
            var passata = await controller.Index(new OreIndexViewModel { Ricerca = "Pini", Settimana = dataPassata.PerIndirizzo() });
            var paginaPassata = Assert.IsType<OreIndexViewModel>(Assert.IsType<ViewResult>(passata).Model);
            Assert.Equal(lunediPassato, paginaPassata.DataRiferimento);
            Assert.Equal(lunediPassato, paginaPassata.Lunedi);
        }

        [Theory]
        [InlineData(2026, 12, 31, 2027, 0)]
        [InlineData(2027, 1, 3, 2027, 250)]
        public async Task Il_riepilogo_servizi_a_cavallo_d_anno_comprende_la_settimana_e_l_anno_di_riferimento(
            int anno, int mese, int giorno, int annoPregressi, int straordinariAttesi)
        {
            using var db = ContestoDiTest.ConSeed();
            var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Pini");
            persona.StraordinariPregressi = 250;
            persona.AnnoStraordinariPregressi = annoPregressi;
            var team = await db.Team.FirstAsync();
            var barca = await db.Barche.FirstAsync();
            var lunedi = new DateOnly(2026, 12, 28);
            var domenica = new DateOnly(2027, 1, 3);
            var ultimoDellAnno = new DateOnly(anno, 12, 31);
            foreach (var data in new[] { lunedi, domenica, ultimoDellAnno })
                db.AssegnazioniTeam.Add(new AssegnazioneTeam
                {
                    BarcaId = barca.Id, TeamId = team.Id, Data = data, Slot = Slot.Dalle6Alle12,
                    Persone = { new AssegnazionePersona { DipendenteId = persona.Id, Ruolo = persona.RuoloPrincipale } }
                });
            await db.SaveChangesAsync();

            var dataRiferimento = new DateOnly(anno, mese, giorno);
            var istante = RichiesteTempo.InizioSlot(dataRiferimento, Slot.Dalle6Alle12);
            var ore = await ServiziDiTest.Validazione(db).Query(new RiepilogoOreQuery
            {
                DipendenteId = persona.Id, Data = dataRiferimento, Istante = istante, IncludiSettimaneDelMese = true
            });
            var inizioAnno = new DateOnly(dataRiferimento.Year, 1, 1);
            var fineAnno = new DateOnly(dataRiferimento.Year, 12, 31);
            var turni = await ServiziDiTest.Turni(db).Query(new TurniRiepilogoOreQuery
            {
                DipendenteId = persona.Id,
                Dal = lunedi < inizioAnno ? lunedi : inizioAnno,
                Al = domenica > fineAnno ? domenica : fineAnno,
                Istante = istante
            });
            var riepilogo = new RiepilogoIndividualeOreViewModel
            {
                NomeCompleto = persona.Utente.Nome,
                Contratto = persona.TipoContratto,
                Lunedi = lunedi,
                Domenica = domenica,
                DataRiferimento = dataRiferimento,
                Ore = ore,
                Turni = turni
            };
            Assert.Equal(straordinariAttesi, ore.StraordinariAnno);
            Assert.Equal(anno == 2026 ? 18 : 12, ore.OreSettimana);
            Assert.Equal(anno == 2026 ? 12 : 6, ore.OreMese);
            Assert.Contains(riepilogo.TurniSettimana, t => t.Data == lunedi);
            Assert.Contains(riepilogo.TurniSettimana, t => t.Data == domenica);
            Assert.Contains(riepilogo.TurniAnno, t => t.Data == ultimoDellAnno);
            Assert.All(riepilogo.TurniAnno, t => Assert.Equal(anno, t.Data.Year));
            Assert.All(riepilogo.TurniMese, t => Assert.Equal(mese, t.Data.Month));
            Assert.NotEmpty(ore.SettimaneDelMese);
        }

        [Fact]
        public async Task Il_controllore_mostra_la_settimana_corrente()
        {
            using var db = ContestoDiTest.ConSeed();
            var oggi = Orologio.Oggi;
            var lunedi = oggi.InizioSettimana();
            var controller = Controller(db);
            var risultato = await controller.Index(new OreIndexViewModel { Ricerca = "Pini", Settimana = oggi.PerIndirizzo() });
            var pagina = Assert.IsType<OreIndexViewModel>(Assert.IsType<ViewResult>(risultato).Model);
            Assert.Equal(lunedi, pagina.Lunedi);
            Assert.Equal(oggi, pagina.DataRiferimento);
        }

        [Theory]
        [InlineData("Conti", 36, 300)]
        [InlineData("Riva", 38, 250)]
        [InlineData("Marini", null, null)]
        public async Task I_riepiloghi_applicano_il_contratto(string cognome, int? monte, int? limite)
        {
            using var db = ContestoDiTest.ConSeed();
            var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == cognome);
            var ore = await ServiziDiTest.Validazione(db).Query(new RiepilogoOreQuery
            {
                DipendenteId = persona.Id, Data = Lunedi, Istante = Istante, IncludiSettimaneDelMese = true
            });
            Assert.Equal(monte, ore.MonteOre);
            Assert.Equal(limite, ore.LimiteStraordinari);
            Assert.Equal(ore.OreMese, ore.SettimaneDelMese.Sum(s => s.Ore));
            Assert.Equal(ore.StraordinariPerMese[Lunedi.Month - 1], ore.SettimaneDelMese.Sum(s => s.Straordinari));
            Assert.Equal(monte.HasValue ? persona.StraordinariPregressi : 0, ore.StraordinariAnno - ore.StraordinariPerMese.Sum());
        }

        [Fact]
        public async Task Richieste_in_attesa_si_aggiungono_alle_ore_confermate_una_volta()
        {
            using var db = ContestoDiTest.ConSeed();
            var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Pini");
            var barca = await db.Barche.FirstAsync();
            var supervisore = await db.Utenti.SingleAsync(u => u.IsSupervisore);
            var team = await db.Team.FirstAsync();
            var data = new DateOnly(2027, 1, 5);
            db.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                BarcaId = barca.Id, TeamId = team.Id, Data = data, Slot = Slot.Dalle6Alle12,
                Persone = { new AssegnazionePersona { DipendenteId = persona.Id, Ruolo = persona.RuoloPrincipale } }
            });
            foreach (var slot in new[] { Slot.Dalle6Alle12, Slot.Dalle12Alle18, Slot.Dalle12Alle18 })
                db.Richieste.Add(new Richiesta
                {
                    DipendenteId = persona.Id, BarcaId = barca.Id, Data = data, Slot = slot,
                    TeamRichiedenteId = team.Id, TeamRichiedenteNomeStorico = team.Nome,
                    RichiedenteId = supervisore.Id, DestinatarioId = supervisore.Id, Stato = StatoRichiesta.InAttesa
                });
            await db.SaveChangesAsync();
            var ore = await ServiziDiTest.Validazione(db).Query(new RiepilogoOreQuery
            {
                DipendenteId = persona.Id, Data = data, Istante = Istante
            });
            Assert.Equal(6, ore.OreSettimana);
            Assert.Equal(12, ore.OreSettimanaConRichieste);
            Assert.Equal(6, ore.OreMese);
        }

        [Fact]
        public async Task Il_filtro_applica_la_soglia_prima_della_paginazione()
        {
            using var db = ContestoDiTest.ConSeed();
            var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Pini");
            persona.StraordinariPregressi = 240;
            persona.AnnoStraordinariPregressi = Oggi.Year;
            await db.SaveChangesAsync();
            var validazione = ServiziDiTest.Validazione(db);
            Assert.DoesNotContain(persona.Id, await validazione.Query(new ViciniAlLimiteStraordinariQuery
            {
                Anno = Oggi.Year
            }));
            persona.StraordinariPregressi++;
            await db.SaveChangesAsync();
            var ids = await validazione.Query(new ViciniAlLimiteStraordinariQuery { Anno = Oggi.Year });
            var anagrafica = ServiziDiTest.Anagrafica(db);
            var elenco = await anagrafica.Query(new ElencoDipendentiQuery { DipendenteIds = ids, Oggi = Oggi });
            Assert.Contains(elenco.Dipendenti, d => d.Id == persona.Id);
            var chiamati = await anagrafica.Query(new ElencoDipendentiQuery
            {
                DipendenteIds = ids, Oggi = Oggi, TipoContratto = TipoContratto.AChiamata
            });
            Assert.Empty(chiamati.Dipendenti);
        }

        [Fact]
        public async Task La_settimana_riporta_solo_assenze_approvate()
        {
            using var db = ContestoDiTest.ConSeed();
            var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Pini");
            var altra = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Ricci");
            db.Assenze.AddRange(
                new Assenza { DipendenteId = persona.Id, Dal = Lunedi.AddDays(-1), Al = Lunedi, Stato = StatoAssenza.Approvata },
                new Assenza { DipendenteId = altra.Id, Dal = Lunedi, Al = Lunedi, Stato = StatoAssenza.InAttesa });
            await db.SaveChangesAsync();
            var assenze = await ServiziDiTest.Assenze(db).Query(new AssenzeDelPeriodoQuery { Dal = Lunedi, Al = Lunedi.AddDays(6) });
            Assert.Equal(7, assenze.Count);
            Assert.Contains(assenze[Lunedi], a => a.DipendenteId == persona.Id);
            Assert.DoesNotContain(assenze[Lunedi], a => a.DipendenteId == altra.Id);
        }

        [Fact]
        public async Task I_turni_mantengono_lo_stato_e_i_periodi_a_cavallo_d_anno()
        {
            using var db = ContestoDiTest.ConSeed();
            var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Pini");
            var team = await db.Team.FirstAsync();
            var barca = await db.Barche.FirstAsync();
            var lunedi = new DateOnly(2026, 12, 28);
            var domenica = lunedi.AddDays(6);
            var istante = RichiesteTempo.InizioSlot(lunedi.AddDays(3), Slot.Dalle6Alle12);
            foreach (var (data, slot, nonSvolto) in new[]
            {
                (lunedi, Slot.Dalle6Alle12, false), (lunedi.AddDays(3), Slot.Dalle0Alle6, true),
                (lunedi.AddDays(3), Slot.Dalle6Alle12, false), (lunedi.AddDays(4), Slot.Dalle6Alle12, false)
            })
                db.AssegnazioniTeam.Add(new AssegnazioneTeam
                {
                    BarcaId = barca.Id, TeamId = team.Id, Data = data, Slot = slot,
                    Persone = { new AssegnazionePersona { DipendenteId = persona.Id, Ruolo = persona.RuoloPrincipale, NonSvolto = nonSvolto } }
                });
            await db.SaveChangesAsync();
            var ore = await ServiziDiTest.Validazione(db).Query(new RiepilogoOreQuery
            {
                DipendenteId = persona.Id, Data = lunedi, Istante = istante, IncludiSettimaneDelMese = true
            });
            var turni = await ServiziDiTest.Turni(db).Query(new TurniRiepilogoOreQuery
            {
                DipendenteId = persona.Id,
                Dal = lunedi,
                Al = domenica,
                Istante = istante
            });
            var riepilogo = new RiepilogoIndividualeOreViewModel
            {
                NomeCompleto = "Marta Pini",
                Contratto = persona.TipoContratto,
                Lunedi = lunedi,
                Domenica = domenica,
                DataRiferimento = lunedi,
                Ore = ore,
                Turni = turni
            };
            Assert.Equal(new[] { StatoTurnoRiepilogo.Svolto, StatoTurnoRiepilogo.NonSvolto, StatoTurnoRiepilogo.InCorso, StatoTurnoRiepilogo.Previsto },
                riepilogo.TurniSettimana.Select(t => t.Stato));
            Assert.Equal(0, riepilogo.TurniSettimana[1].Ore);
            Assert.Equal(3, riepilogo.TurniAnno.Count);
            Assert.Equal(3, riepilogo.TurniMese.Count);
            Assert.Equal(18, ore.OreSettimana);
            Assert.Equal(12, ore.OreMese);
        }

        [Fact]
        public async Task Lo_straordinario_a_cavallo_d_anno_compare_nel_mese_del_turno()
        {
            using var db = ContestoDiTest.ConSeed();
            var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Pini");
            var team = await db.Team.FirstAsync();
            var barca = await db.Barche.FirstAsync();
            var lunedi = new DateOnly(2026, 12, 28);
            foreach (var giorno in Enumerable.Range(0, 7))
                db.AssegnazioniTeam.Add(new AssegnazioneTeam
                {
                    BarcaId = barca.Id, TeamId = team.Id, Data = lunedi.AddDays(giorno), Slot = Slot.Dalle6Alle12,
                    Persone = { new AssegnazionePersona { DipendenteId = persona.Id, Ruolo = persona.RuoloPrincipale } }
                });
            await db.SaveChangesAsync();
            var ore = await ServiziDiTest.Validazione(db).Query(new RiepilogoOreQuery
            {
                DipendenteId = persona.Id, Data = new DateOnly(2027, 1, 1), Istante = Istante, IncludiSettimaneDelMese = true
            });
            Assert.Equal(42, ore.OreSettimana);
            Assert.Equal(18, ore.OreMese);
            Assert.Equal(6, ore.StraordinariAnno);
            Assert.Equal(6, ore.StraordinariPerMese[0]);
            var settimana = Assert.Single(ore.SettimaneDelMese);
            Assert.Equal(lunedi, settimana.Lunedi);
            Assert.Equal(18, settimana.Ore);
            Assert.Equal(6, settimana.Straordinari);
        }
    }
}
