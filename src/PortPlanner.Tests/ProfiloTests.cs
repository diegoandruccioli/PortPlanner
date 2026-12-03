using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Validazione;
using DipendentePersona = PortPlanner.Domain.Dipendente;

namespace PortPlanner.Tests
{
    public class ProfiloTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);
        private static readonly DateTimeOffset IstanteDiProva = new(2026, 11, 17, 12, 0, 0, TimeSpan.FromHours(1));

        private static PortPlannerDbContext ContestoConSeed()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var contesto = new PortPlannerDbContext(options);
            DataGenerator.Initialize(contesto, Oggi);
            return contesto;
        }

        private static DipendentePersona Persona(PortPlannerDbContext contesto, string cognome) =>
            contesto.Dipendenti.Include(d => d.Utente).Single(d => d.Utente.Cognome == cognome);

        private static ProfiloService Servizio(PortPlannerDbContext contesto) =>
            new(contesto, new ValidazioneService(contesto));

        private static ProfiloQuery Query(DipendentePersona dipendente) => new()
        {
            DipendenteId = dipendente.Id,
            Oggi = Oggi,
            Istante = IstanteDiProva
        };

        [Fact]
        public async Task Il_profilo_a_contratto_riusa_il_riepilogo_senza_straordinari_settimanali()
        {
            using var contesto = ContestoConSeed();
            var neri = Persona(contesto, "Neri");

            var profilo = await Servizio(contesto).Query(Query(neri));

            Assert.Equal(24, profilo.OreSettimana);
            Assert.Equal(36, profilo.OreSettimanali);
            Assert.Equal(0, profilo.StraordinariSettimana);
            Assert.Equal(52, profilo.StraordinariAnno);
            Assert.Equal(300, profilo.LimiteStraordinari);
        }

        [Fact]
        public async Task Il_profilo_a_contratto_riusa_le_regole_per_gli_straordinari_settimanali()
        {
            using var contesto = ContestoConSeed();
            var neri = Persona(contesto, "Neri");
            var turniEsistenti = await contesto.AssegnazioniPersone
                .Where(p => p.DipendenteId == neri.Id)
                .ToListAsync();
            contesto.AssegnazioniPersone.RemoveRange(turniEsistenti);

            var barcaId = await contesto.Barche.Select(b => b.Id).FirstAsync();
            var teamId = await contesto.Team.Select(t => t.Id).FirstAsync();
            var inizioSettimana = RegoleContrattuali.InizioSettimana(Oggi);
            contesto.AssegnazioniTeam.AddRange(Enumerable.Range(0, 7).Select(giorno =>
                new AssegnazioneTeam
                {
                    BarcaId = barcaId,
                    TeamId = teamId,
                    Data = inizioSettimana.AddDays(giorno),
                    Slot = Slot.Dalle6Alle12,
                    Origine = OrigineAssegnazione.Supervisore,
                    Persone =
                    {
                        new AssegnazionePersona
                        {
                            DipendenteId = neri.Id,
                            Ruolo = neri.RuoloPrincipale
                        }
                    }
                }));
            await contesto.SaveChangesAsync();

            var profilo = await Servizio(contesto).Query(Query(neri));

            Assert.Equal(42, profilo.OreSettimana);
            Assert.Equal(6, profilo.StraordinariSettimana);
            Assert.Equal(58, profilo.StraordinariAnno);
        }

        [Fact]
        public async Task Il_profilo_a_chiamata_non_restituisce_dati_della_card_ore()
        {
            using var contesto = ContestoConSeed();
            var marini = Persona(contesto, "Marini");

            var profilo = await Servizio(contesto).Query(Query(marini));

            Assert.Equal(TipoContratto.AChiamata, profilo.TipoContratto);
            Assert.Null(profilo.OreSettimana);
            Assert.Null(profilo.StraordinariSettimana);
            Assert.Null(profilo.StraordinariAnno);
            Assert.Null(profilo.LimiteStraordinari);
        }

        [Fact]
        public async Task Il_profilo_espone_i_contatti_e_l_assenza_di_patenti()
        {
            using var contesto = ContestoConSeed();
            var sara = Persona(contesto, "Fontana");
            var patenti = await contesto.Patenti.Where(p => p.DipendenteId == sara.Id).ToListAsync();
            contesto.Patenti.RemoveRange(patenti);
            await contesto.SaveChangesAsync();

            var profilo = await Servizio(contesto).Query(Query(sara));

            Assert.Equal(sara.Telefono, profilo.Telefono);
            Assert.Equal(sara.Utente.Email, profilo.Email);
            Assert.Empty(profilo.Patenti);
        }
    }
}
