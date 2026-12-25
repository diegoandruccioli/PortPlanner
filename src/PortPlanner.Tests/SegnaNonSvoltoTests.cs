using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Notifiche;

namespace PortPlanner.Tests
{
    // «Segna come non svolto» (#118, D39): solo turni già iniziati, con avviso al dipendente e annullo.
    public class SegnaNonSvoltoTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateOnly Giorno = Oggi.AddDays(-2);
        private static readonly DateTimeOffset DopoIlTurno = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);

        // Un turno di Pini in uno slot del giorno indicato (il giorno di prova è già passato).
        private static async Task<(Guid Id, Guid DipendenteId)> NuovoTurno(PortPlannerDbContext db, DateOnly data, Slot slot = Slot.Dalle6Alle12)
        {
            var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Pini");
            var assegnazione = new AssegnazioneTeam
            {
                BarcaId = (await db.Barche.FirstAsync()).Id, TeamId = (await db.Team.FirstAsync()).Id, Data = data, Slot = slot,
                Persone = { new AssegnazionePersona { DipendenteId = persona.Id, Ruolo = persona.RuoloPrincipale } }
            };
            db.AssegnazioniTeam.Add(assegnazione);
            await db.SaveChangesAsync();
            return (assegnazione.Persone.Single().Id, persona.Id);
        }

        private static List<Notifica> Correzioni(PortPlannerDbContext db, Guid dipendenteId) =>
            db.Notifiche.Where(n => n.DipendenteId == dipendenteId && n.Tipo == TipoNotifica.CorrezioneOre).ToList();

        [Fact]
        public async Task Un_turno_passato_si_segna_e_il_dipendente_riceve_la_correzione()
        {
            using var db = ContestoDiTest.ConSeed();
            var (id, dipendenteId) = await NuovoTurno(db, Giorno);

            var esito = await ServiziDiTest.Pianificazione(db).Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = id, Istante = DopoIlTurno });

            Assert.True((await db.AssegnazioniPersone.SingleAsync(p => p.Id == id)).NonSvolto);
            var notifica = Assert.Single(Correzioni(db, dipendenteId));
            Assert.Equal("Correzione delle tue ore", notifica.Titolo);
            Assert.EndsWith("segnato come non svolto", notifica.Dettaglio);
            Assert.Equal("/Dipendente/Ore", notifica.Link);
            Assert.False(notifica.Letto);
            Assert.Equal(new[] { notifica.Id }, esito.NotificaIds);
            Assert.Equal(new[] { notifica.Id }, esito.NotifichePerDipendente[dipendenteId]);
            Assert.Equal("Marta Pini", esito.NomeDipendente);
        }

        [Fact]
        public async Task Un_turno_in_corso_si_puo_segnare()
        {
            using var db = ContestoDiTest.ConSeed();
            var (id, _) = await NuovoTurno(db, Oggi, Slot.Dalle6Alle12);
            var inizio = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle6Alle12);

            await ServiziDiTest.Pianificazione(db).Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = id, Istante = inizio });

            Assert.True((await db.AssegnazioniPersone.SingleAsync(p => p.Id == id)).NonSvolto);
        }

        [Fact]
        public async Task Un_turno_futuro_e_rifiutato_e_non_cambia_nulla()
        {
            using var db = ContestoDiTest.ConSeed();
            var (id, dipendenteId) = await NuovoTurno(db, Oggi.AddDays(3));

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Pianificazione(db).Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = id, Istante = DopoIlTurno }));

            Assert.Contains("non è ancora iniziato", errore.Message);
            Assert.False((await db.AssegnazioniPersone.SingleAsync(p => p.Id == id)).NonSvolto);
            Assert.Empty(Correzioni(db, dipendenteId));
        }

        [Fact]
        public async Task Un_turno_gia_segnato_o_inesistente_e_rifiutato()
        {
            using var db = ContestoDiTest.ConSeed();
            var (id, _) = await NuovoTurno(db, Giorno);
            var servizio = ServiziDiTest.Pianificazione(db);
            await servizio.Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = id, Istante = DopoIlTurno });

            var doppio = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = id, Istante = DopoIlTurno }));
            var inesistente = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = Guid.NewGuid(), Istante = DopoIlTurno }));

            Assert.Contains("già segnato", doppio.Message);
            Assert.Contains("non esiste più", inesistente.Message);
        }

        [Fact]
        public async Task L_anteprima_mostra_le_ore_prima_e_dopo_e_il_comando_le_toglie_davvero()
        {
            using var db = ContestoDiTest.ConSeed();
            var (id, dipendenteId) = await NuovoTurno(db, Giorno);
            var servizio = ServiziDiTest.Pianificazione(db);

            var anteprima = await servizio.Query(new NonSvoltoAnteprimaQuery
            {
                AssegnazionePersonaId = id,
                Istante = DopoIlTurno
            });
            await servizio.Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = id, Istante = DopoIlTurno });
            var dopo = await ServiziDiTest.Validazione(db).Query(new RiepilogoOreQuery
            {
                DipendenteId = dipendenteId, Data = Giorno, Istante = DopoIlTurno
            });

            Assert.Equal("Marta Pini", anteprima.NomeDipendente);
            Assert.Equal(anteprima.OreSettimanaPrima - 6, anteprima.OreSettimanaDopo);
            Assert.Equal(anteprima.OreMesePrima - 6, anteprima.OreMeseDopo);
            Assert.Equal(anteprima.OreSettimanaDopo, dopo.OreSettimana);
            Assert.Equal(anteprima.OreMeseDopo, dopo.OreMese);
        }

        [Fact]
        public async Task L_anteprima_di_un_turno_futuro_e_rifiutata()
        {
            using var db = ContestoDiTest.ConSeed();
            var (id, _) = await NuovoTurno(db, Oggi.AddDays(3));

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Pianificazione(db).Query(new NonSvoltoAnteprimaQuery
                {
                    AssegnazionePersonaId = id,
                    Istante = DopoIlTurno
                }));
        }

        [Fact]
        public async Task Il_riepilogo_ore_indica_quali_turni_si_possono_segnare()
        {
            using var db = ContestoDiTest.ConSeed();
            var (passato, dipendenteId) = await NuovoTurno(db, Giorno);
            var (futuro, _) = await NuovoTurno(db, Oggi.AddDays(3));
            var (segnato, _) = await NuovoTurno(db, Giorno, Slot.Dalle12Alle18);
            await ServiziDiTest.Pianificazione(db).Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = segnato, Istante = DopoIlTurno });

            var turni = await ServiziDiTest.Turni(db).Query(new TurniRiepilogoOreQuery
            {
                DipendenteId = dipendenteId,
                Dal = Giorno,
                Al = Oggi.AddDays(3),
                Istante = DopoIlTurno
            });

            Assert.True(turni.Single(t => t.AssegnazionePersonaId == passato).Segnabile);
            Assert.False(turni.Single(t => t.AssegnazionePersonaId == futuro).Segnabile);
            var giaSegnato = turni.Single(t => t.AssegnazionePersonaId == segnato);
            Assert.False(giaSegnato.Segnabile);
            Assert.Equal(StatoTurnoRiepilogo.NonSvolto, giaSegnato.Stato);
            Assert.Equal(0, giaSegnato.Ore);
        }

        [Fact]
        public async Task Annullando_la_notifica_non_letta_sparisce_e_il_turno_torna_come_prima()
        {
            using var db = ContestoDiTest.ConSeed();
            var (id, dipendenteId) = await NuovoTurno(db, Giorno);
            var servizio = ServiziDiTest.Pianificazione(db);
            var esito = await servizio.Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = id, Istante = DopoIlTurno });

            var annullo = await servizio.Handle(new AnnullaNonSvoltoCommand
            {
                AssegnazionePersonaId = id, NotificaIds = esito.NotificaIds, Istante = DopoIlTurno
            });

            Assert.False((await db.AssegnazioniPersone.SingleAsync(p => p.Id == id)).NonSvolto);
            Assert.Empty(Correzioni(db, dipendenteId));
            Assert.Equal(esito.NotificaIds, annullo.NotificaIds);
        }

        [Fact]
        public async Task Annullando_la_notifica_gia_letta_resta_e_ne_arriva_una_sola_di_ripristino()
        {
            using var db = ContestoDiTest.ConSeed();
            var (id, dipendenteId) = await NuovoTurno(db, Giorno);
            var servizio = ServiziDiTest.Pianificazione(db);
            var esito = await servizio.Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = id, Istante = DopoIlTurno });
            (await db.Notifiche.SingleAsync(n => n.Id == esito.NotificaIds[0])).Letto = true;
            await db.SaveChangesAsync();
            var annulla = new AnnullaNonSvoltoCommand
            {
                AssegnazionePersonaId = id, NotificaIds = esito.NotificaIds, Istante = DopoIlTurno.AddMinutes(5)
            };

            await servizio.Handle(annulla);

            var notifiche = Correzioni(db, dipendenteId);
            Assert.Equal(2, notifiche.Count);
            Assert.Contains(notifiche, n => n.Dettaglio.EndsWith("segnato come non svolto") && n.Letto);
            Assert.Contains(notifiche, n => n.Dettaglio.EndsWith("ripristinato come svolto") && !n.Letto);

            // Un secondo annullo è rifiutato: il turno non è più segnato, quindi nessuna correzione in più.
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(annulla));
            Assert.Equal(2, Correzioni(db, dipendenteId).Count);
        }

        [Fact]
        public async Task Annullare_un_turno_non_segnato_e_rifiutato()
        {
            using var db = ContestoDiTest.ConSeed();
            var (id, _) = await NuovoTurno(db, Giorno);

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Pianificazione(db).Handle(
                new AnnullaNonSvoltoCommand { AssegnazionePersonaId = id, Istante = DopoIlTurno }));

            Assert.Contains("non risulta più segnato", errore.Message);
        }

        [Fact]
        public async Task Annullando_non_si_toccano_le_notifiche_di_un_altro_slot()
        {
            using var db = ContestoDiTest.ConSeed();
            var (primo, dipendenteId) = await NuovoTurno(db, Giorno);
            var (secondo, _) = await NuovoTurno(db, Giorno, Slot.Dalle12Alle18);
            var servizio = ServiziDiTest.Pianificazione(db);
            var esitoPrimo = await servizio.Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = primo, Istante = DopoIlTurno });
            var esitoSecondo = await servizio.Handle(new SegnaNonSvoltoCommand { AssegnazionePersonaId = secondo, Istante = DopoIlTurno });

            await servizio.Handle(new AnnullaNonSvoltoCommand
            {
                AssegnazionePersonaId = primo, NotificaIds = esitoPrimo.NotificaIds.Concat(esitoSecondo.NotificaIds).ToList(),
                Istante = DopoIlTurno
            });

            var rimasta = Assert.Single(Correzioni(db, dipendenteId));
            Assert.Equal(esitoSecondo.NotificaIds[0], rimasta.Id);
        }

        [Fact]
        public async Task Chi_ha_un_turno_non_svolto_in_un_sito_non_risulta_occupato_in_un_altro_nello_stesso_slot()
        {
            using var db = ContestoDiTest.ConSeed();
            var barcaB = await db.Barche.SingleAsync(b => b.Nome == "Barca B");
            var persone = await db.AssegnazioniPersone
                .Where(p => p.AssegnazioneTeam.BarcaId == barcaB.Id && p.AssegnazioneTeam.Data == Oggi
                    && p.AssegnazioneTeam.Slot == Slot.Dalle12Alle18).ToListAsync();
            Assert.NotEmpty(persone);

            var prima = await PianificazioneService.OccupatiAltrove(db, Guid.NewGuid(), Oggi, Slot.Dalle12Alle18);
            foreach (var persona in persone)
                persona.NonSvolto = true;
            await db.SaveChangesAsync();
            var dopo = await PianificazioneService.OccupatiAltrove(db, Guid.NewGuid(), Oggi, Slot.Dalle12Alle18);

            Assert.All(persone, p => Assert.Contains(p.DipendenteId, prima.Keys));
            Assert.All(persone, p => Assert.DoesNotContain(p.DipendenteId, dopo.Keys));
        }

        [Fact]
        public async Task Rimuovendo_e_ripristinando_lo_slot_il_flag_non_svolto_resta()
        {
            using var db = ContestoDiTest.ConSeed();
            var turno = await db.AssegnazioniTeam.Include(a => a.Persone)
                .FirstAsync(a => a.Data == Oggi && a.Persone.Any());
            var persona = turno.Persone.First();
            persona.NonSvolto = true;
            await db.SaveChangesAsync();
            var servizio = ServiziDiTest.Pianificazione(db);

            var esito = await servizio.Handle(new RimuoviTeamCommand
            {
                BarcaId = turno.BarcaId, Data = Oggi, Slot = turno.Slot, TeamAttualeId = turno.TeamId, Oggi = Oggi
            });
            await servizio.Handle(new RipristinaSlotCommand
            {
                BarcaId = turno.BarcaId, Data = Oggi, Slot = turno.Slot, Precedente = esito.Precedente, TeamAttualeId = null, Oggi = Oggi
            });

            var ripristinato = await db.AssegnazioniPersone
                .SingleAsync(p => p.DipendenteId == persona.DipendenteId && p.AssegnazioneTeam.BarcaId == turno.BarcaId
                    && p.AssegnazioneTeam.Data == Oggi && p.AssegnazioneTeam.Slot == turno.Slot);
            Assert.True(ripristinato.NonSvolto);
        }
    }
}
