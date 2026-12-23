using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Tests
{
    // Un turno segnato «non svolto» non conta per le ore, gli straordinari e i riposi (D22): fissa il
    // comportamento che il comando «Segna come non svolto» (#118) deve poter usare senza toccare altro.
    public class NonSvoltoCaratterizzazioneTests
    {
        private static readonly DateOnly Lunedi = new(2026, 12, 7);

        private static async Task<(PortPlannerDbContext Db, Dipendente Persona)> PersonaA36ConSetteTurni(int giornoNonSvolto)
        {
            var db = ContestoDiTest.ConSeed();
            var persona = await db.Dipendenti.SingleAsync(d => d.Utente.Cognome == "Pini");
            persona.TipoContratto = TipoContratto.AContratto;
            persona.OreSettimanali = 36;
            persona.DataInizioContratto = new DateOnly(2020, 1, 1);
            persona.DataFineContratto = null;
            var team = await db.Team.FirstAsync();
            var barca = await db.Barche.FirstAsync();
            for (var giorno = 0; giorno < 7; giorno++)
                db.AssegnazioniTeam.Add(new AssegnazioneTeam
                {
                    BarcaId = barca.Id, TeamId = team.Id, Data = Lunedi.AddDays(giorno), Slot = Slot.Dalle6Alle12,
                    Persone = { new AssegnazionePersona
                    {
                        DipendenteId = persona.Id, Ruolo = persona.RuoloPrincipale, NonSvolto = giorno == giornoNonSvolto
                    } }
                });
            await db.SaveChangesAsync();
            return (db, persona);
        }

        private static Task<RiepilogoOreDTO> Riepilogo(PortPlannerDbContext db, Guid dipendenteId) =>
            ServiziDiTest.Validazione(db).Query(new RiepilogoOreQuery
            {
                DipendenteId = dipendenteId, Data = Lunedi,
                Istante = RichiesteTempo.InizioSlot(Lunedi.AddDays(7), Slot.Dalle0Alle6)
            });

        [Fact]
        public async Task Sette_turni_a_36_ore_producono_6_ore_di_straordinario()
        {
            var (db, persona) = await PersonaA36ConSetteTurni(giornoNonSvolto: -1);
            using var _ = db;

            var ore = await Riepilogo(db, persona.Id);

            Assert.Equal(42, ore.OreSettimana);
            Assert.Equal(6, ore.StraordinariSettimana);
        }

        [Fact]
        public async Task Un_turno_non_svolto_toglie_ore_e_straordinari_della_settimana()
        {
            var (db, persona) = await PersonaA36ConSetteTurni(giornoNonSvolto: 3);
            using var _ = db;

            var ore = await Riepilogo(db, persona.Id);

            Assert.Equal(36, ore.OreSettimana);
            Assert.Equal(0, ore.StraordinariSettimana);
            Assert.Equal(0, ore.StraordinariPerMese[11]);
        }
    }
}
