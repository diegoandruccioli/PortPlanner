using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    public class TurniDipendenteTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);

        private static Dipendente Persona(PortPlannerDbContext contesto, string nome) =>
            contesto.Dipendenti.Include(d => d.Utente).Single(d => d.Utente.Nome == nome);

        private static Task<TurniDipendenteDTO> Query(PortPlannerDbContext contesto, Guid dipendenteId, DateTimeOffset? istante = null) =>
            ServiziDiTest.Turni(contesto).Query(new TurniDipendenteQuery
            {
                DipendenteId = dipendenteId,
                Istante = istante ?? Istante,
                Oggi = Oggi
            });

        [Fact]
        public async Task Assegnazione_a_turno_iniziato_e_notifica_scadono_insieme()
        {
            using var db = ContestoDiTest.ConSeed();
            var id = Persona(db, "Sara").Id;
            var persona = await db.AssegnazioniPersone.Include(p => p.AssegnazioneTeam)
                .SingleAsync(p => p.DipendenteId == id && p.AssegnazioneTeam.Data == Oggi);
            var turno = persona.AssegnazioneTeam;
            var istante = RichiesteTempo.InizioSlot(Oggi, turno.Slot).AddMinutes(1);
            var fine = RichiesteTempo.FineSlot(Oggi, turno.Slot);
            persona.AssegnatoIl = istante;
            var notifica = NotificheService.PreparaNuovoTurno(id, turno.BarcaId, Oggi, turno.Slot, "Barca A", "Sito 1", istante);
            db.Notifiche.Add(notifica);
            await db.SaveChangesAsync();

            var servizio = ServiziDiTest.Notifiche(db);
            var query = new NotificheQuery { DipendenteId = id, Turni = await Query(db, id, istante) };
            var oggi = query.Turni.Giorni.Single(g => g.Data == Oggi);
            Assert.Equal(fine, Assert.Single(oggi.Turni).PreavvisoFinoAl);
            Assert.Equal(fine, (await servizio.Query(query)).Single(n => n.Id == notifica.Id).PreavvisoFinoAl);

            query.Turni = await Query(db, id, fine);
            Assert.DoesNotContain(query.Turni.Giorni, g => g.Data == Oggi);
            Assert.Null((await servizio.Query(query)).Single(n => n.Id == notifica.Id).PreavvisoFinoAl);
        }

        [Fact]
        public async Task I_turni_sono_isolati_per_dipendente()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luigi = Persona(contesto, "Luigi");
            var sara = Persona(contesto, "Sara");

            var risultatoLuigi = await Query(contesto, luigi.Id);
            var risultatoSara = await Query(contesto, sara.Id);
            var turniLuigi = risultatoLuigi.Giorni
                .SelectMany(g => g.Turni.Select(t => (g.Data, t.Slot, t.BarcaNome)))
                .ToList();
            var turniSara = risultatoSara.Giorni
                .SelectMany(g => g.Turni.Select(t => (g.Data, t.Slot, t.BarcaNome)))
                .ToList();

            Assert.Equal(3, turniLuigi.Count);
            Assert.Equal(new[] { Oggi.AddDays(1), Oggi.AddDays(3), Oggi.AddDays(6) }, risultatoLuigi.Giorni.Select(g => g.Data));
            Assert.False(turniLuigi.SequenceEqual(turniSara));
        }

        [Fact]
        public async Task Non_svolto_e_turni_gia_terminati_sono_esclusi()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luigi = Persona(contesto, "Luigi");
            var sara = Persona(contesto, "Sara");
            var luigiAssegnazioni = contesto.AssegnazioniPersone
                .Where(p => p.DipendenteId == luigi.Id)
                .OrderBy(p => p.AssegnazioneTeam.Data)
                .ToList();
            luigiAssegnazioni[0].NonSvolto = true;

            var turnoPassato = contesto.AssegnazioniPersone
                .Include(p => p.AssegnazioneTeam)
                .First(p => p.DipendenteId == sara.Id);
            turnoPassato.DipendenteId = luigi.Id;
            turnoPassato.AssegnazioneTeam.Data = Oggi;
            turnoPassato.AssegnazioneTeam.Slot = Slot.Dalle6Alle12;
            await contesto.SaveChangesAsync();

            var risultato = await Query(contesto, luigi.Id, RichiesteTempo.InizioSlot(Oggi, Slot.Dalle12Alle18));

            Assert.Equal(2, risultato.Giorni.Sum(g => g.Turni.Count));
            Assert.DoesNotContain(risultato.Giorni, g => g.Data == Oggi);
        }

        [Fact]
        public async Task I_confini_di_oggi_distinguono_turno_terminato_in_corso_e_futuro()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luigi = Persona(contesto, "Luigi");
            var assegnazioniEsistenti = contesto.AssegnazioniPersone
                .Where(p => p.DipendenteId == luigi.Id)
                .Select(p => p.AssegnazioneTeamId)
                .ToHashSet();
            var righeOggi = contesto.AssegnazioniPersone
                .Include(p => p.AssegnazioneTeam)
                .Where(p => p.DipendenteId != luigi.Id && !assegnazioniEsistenti.Contains(p.AssegnazioneTeamId))
                .AsEnumerable()
                .GroupBy(p => p.AssegnazioneTeamId)
                .Select(g => g.First())
                .Take(3)
                .ToList();
            var slot = new[] { Slot.Dalle6Alle12, Slot.Dalle12Alle18, Slot.Dalle18Alle24 };

            for (var i = 0; i < righeOggi.Count; i++)
            {
                righeOggi[i].DipendenteId = luigi.Id;
                righeOggi[i].AssegnazioneTeam.Data = Oggi;
                righeOggi[i].AssegnazioneTeam.Slot = slot[i];
            }
            await contesto.SaveChangesAsync();

            var risultato = await Query(contesto, luigi.Id, RichiesteTempo.InizioSlot(Oggi, Slot.Dalle12Alle18));
            var turniOggi = risultato.Giorni.Single(g => g.Data == Oggi).Turni;

            Assert.Equal(new[] { Slot.Dalle12Alle18, Slot.Dalle18Alle24 }, turniOggi.Select(t => t.Slot));
            Assert.Equal(new[] { true, false }, turniOggi.Select(t => t.InCorso));
        }

        [Fact]
        public async Task Turni_multipli_sono_ordinati_e_raggruppati_per_giorno()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luigi = Persona(contesto, "Luigi");
            var assegnazioni = contesto.AssegnazioniPersone
                .Include(p => p.AssegnazioneTeam)
                .Where(p => p.DipendenteId == luigi.Id)
                .OrderBy(p => p.AssegnazioneTeam.Data)
                .ToList();

            assegnazioni[0].AssegnazioneTeam.Data = Oggi.AddDays(3);
            assegnazioni[0].AssegnazioneTeam.Slot = Slot.Dalle18Alle24;
            assegnazioni[1].AssegnazioneTeam.Data = Oggi.AddDays(1);
            assegnazioni[2].AssegnazioneTeam.Data = Oggi.AddDays(3);
            assegnazioni[2].AssegnazioneTeam.Slot = Slot.Dalle6Alle12;
            await contesto.SaveChangesAsync();

            var giorni = (await Query(contesto, luigi.Id)).Giorni;

            Assert.Equal(new[] { Oggi.AddDays(1), Oggi.AddDays(3) }, giorni.Select(g => g.Data));
            Assert.Equal(new[] { Slot.Dalle6Alle12, Slot.Dalle18Alle24 }, giorni[1].Turni.Select(t => t.Slot));
        }

        [Fact]
        public async Task Nessun_turno_restituisce_una_lista_vuota()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var sara = Persona(contesto, "Sara");
            foreach (var turno in contesto.AssegnazioniPersone.Where(p => p.DipendenteId == sara.Id))
                turno.NonSvolto = true;
            await contesto.SaveChangesAsync();

            var risultato = await Query(contesto, sara.Id);

            Assert.Empty(risultato.Giorni);
        }

        [Fact]
        public async Task Luigi_Marini_ha_i_tre_turni_futuri_del_seed()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luigi = Persona(contesto, "Luigi");

            var turni = (await Query(contesto, luigi.Id)).Giorni.SelectMany(g => g.Turni).ToList();

            Assert.Equal(3, turni.Count);
        }
    }
}
