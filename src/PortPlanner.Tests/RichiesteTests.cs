using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Tests
{
    public class RichiesteTests
    {
        private static readonly DateOnly Oggi = new(2026, 12, 1);
        private static readonly DateTime Adesso = new(2026, 12, 1, 8, 0, 0);

        private sealed class Scenario : IDisposable
        {
            public PortPlannerDbContext Context { get; }
            public RichiesteService Service { get; }
            public Guid PersonaId { get; } = Guid.NewGuid();
            public Guid BarcaId { get; } = Guid.NewGuid();
            public Guid TeamRichiedenteId { get; } = Guid.NewGuid();
            public Guid TeamDestinatarioId { get; } = Guid.NewGuid();
            public Guid RichiedenteId { get; } = Guid.NewGuid();
            public Guid DecisoreId { get; } = Guid.NewGuid();

            public Scenario()
            {
                var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                    .UseInMemoryDatabase(Guid.NewGuid().ToString())
                    .Options;
                Context = new PortPlannerDbContext(options);
                Service = new RichiesteService(Context);

                var utenteRichiedente = new Utente { Id = RichiedenteId, Nome = "Anna", Cognome = "Conti", Email = "anna@portplanner.it", PasswordHash = "x" };
                var utenteDecisore = new Utente { Id = DecisoreId, Nome = "Mario", Cognome = "Rossi", Email = "mario@portplanner.it", PasswordHash = "x" };
                var utentePersona = new Utente { Id = Guid.NewGuid(), Nome = "Luigi", Cognome = "Marini", Email = "luigi@portplanner.it", PasswordHash = "x" };
                var teamRichiedente = new Team { Id = TeamRichiedenteId, Nome = "Team 1" };
                var teamDestinatario = new Team { Id = TeamDestinatarioId, Nome = "Team 2" };
                var persona = new Dipendente
                {
                    Id = PersonaId,
                    Utente = utentePersona,
                    UtenteId = utentePersona.Id,
                    Team = teamDestinatario,
                    TeamId = TeamDestinatarioId,
                    DataInizioContratto = Oggi,
                    RuoloPrincipale = Ruolo.Muletista
                };
                var sito = new Sito { Id = Guid.NewGuid(), Nome = "Sito 1", Ordine = 1 };
                var barca = new Barca
                {
                    Id = BarcaId,
                    Nome = "Barca A",
                    Sito = sito,
                    SitoId = sito.Id,
                    Arrivo = Oggi,
                    Partenza = Oggi.AddDays(20),
                    TipoMerce = TipoMerce.Container,
                    QuantitaMerce = 100
                };

                Context.AddRange(utenteRichiedente, utenteDecisore, utentePersona, teamRichiedente, teamDestinatario, persona, sito, barca);
                Context.SaveChanges();
            }

            public Task<RichiestaDTO> Crea(Guid? teamRichiedenteId = null, DateOnly? data = null) =>
                Service.CreaAsync(new CreaRichiestaCommand
                {
                    DipendenteId = PersonaId,
                    BarcaId = BarcaId,
                    Data = data ?? Oggi.AddDays(2),
                    Slot = Slot.Dalle6Alle12,
                    Ruolo = Ruolo.Muletista,
                    TeamRichiedenteId = teamRichiedenteId ?? TeamRichiedenteId,
                    RichiedenteId = RichiedenteId
                });

            public void Dispose() => Context.Dispose();
        }

        [Fact]
        public async Task Richiesta_in_attesa_avvisa_ma_non_blocca_un_altro_team_nello_stesso_slot()
        {
            using var scenario = new Scenario();

            var prima = await scenario.Crea();
            var seconda = await scenario.Crea(Guid.NewGuid());

            Assert.Equal(StatoRichiesta.InAttesa, prima.Stato);
            Assert.False(prima.AvvisoRichiestaAltroTeam);
            Assert.True(seconda.AvvisoRichiestaAltroTeam);
            Assert.Equal(2, scenario.Context.Richieste.Count());
        }

        [Fact]
        public async Task Accettare_crea_assegnazione_persona_e_registra_decisione()
        {
            using var scenario = new Scenario();
            var richiesta = await scenario.Crea();

            var esito = await scenario.Service.AccettaAsync(richiesta.Id, scenario.DecisoreId, Adesso);

            var assegnazione = scenario.Context.AssegnazioniPersone.Include(p => p.AssegnazioneTeam).Single();
            Assert.Equal(StatoRichiesta.Accettata, esito.Stato);
            Assert.Equal(scenario.PersonaId, assegnazione.DipendenteId);
            Assert.Equal(Ruolo.Muletista, assegnazione.Ruolo);
            Assert.Equal(scenario.TeamRichiedenteId, assegnazione.AssegnazioneTeam.TeamId);
            Assert.Equal(scenario.DecisoreId, scenario.Context.Richieste.Single().DecisaDaId);
            Assert.Equal(Adesso, scenario.Context.Richieste.Single().DecisaIl);
        }

        [Fact]
        public async Task Rifiutare_registra_lo_stato_e_il_decisore()
        {
            using var scenario = new Scenario();
            var richiesta = await scenario.Crea();

            var esito = await scenario.Service.RifiutaAsync(richiesta.Id, scenario.DecisoreId, Adesso);

            Assert.Equal(StatoRichiesta.Rifiutata, esito.Stato);
            Assert.Equal(scenario.DecisoreId, scenario.Context.Richieste.Single().DecisaDaId);
            Assert.Empty(scenario.Context.AssegnazioniPersone);
        }

        [Fact]
        public async Task Richiesta_scade_all_inizio_dello_slot_e_non_puo_essere_accettata_tardi()
        {
            using var scenario = new Scenario();
            var inizioSlot = Oggi.AddDays(2).ToDateTime(TimeOnly.MinValue).AddHours(Slot.Dalle6Alle12.OraInizio());
            var richiesta = await scenario.Crea();

            var scadute = await scenario.Service.ScadiAsync(inizioSlot);
            var esitoTardivo = await scenario.Service.AccettaAsync(richiesta.Id, scenario.DecisoreId, inizioSlot.AddMinutes(1));

            Assert.Equal(1, scadute);
            Assert.Equal(StatoRichiesta.Scaduta, esitoTardivo.Stato);
            Assert.Equal(inizioSlot, scenario.Context.Richieste.Single().DecisaIl);
            Assert.Empty(scenario.Context.AssegnazioniPersone);
        }

        [Fact]
        public async Task Richiesta_per_persona_senza_team_e_destinata_al_supervisore()
        {
            using var scenario = new Scenario();
            var persona = scenario.Context.Dipendenti.Single();
            persona.TeamId = null;
            persona.Team = null;
            await scenario.Context.SaveChangesAsync();

            var richiesta = await scenario.Crea();

            Assert.Null(richiesta.TeamDestinatarioId);
        }

        [Fact]
        public async Task Non_si_puo_richiedere_una_persona_del_proprio_team()
        {
            using var scenario = new Scenario();
            var command = new CreaRichiestaCommand
            {
                DipendenteId = scenario.PersonaId,
                BarcaId = scenario.BarcaId,
                Data = Oggi.AddDays(2),
                Slot = Slot.Dalle6Alle12,
                Ruolo = Ruolo.Muletista,
                TeamRichiedenteId = scenario.TeamDestinatarioId,
                RichiedenteId = scenario.RichiedenteId
            };

            await Assert.ThrowsAsync<InvalidOperationException>(() => scenario.Service.CreaAsync(command));
        }
    }
}
