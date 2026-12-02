using PortPlanner.Services.GestioneTeam;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    public class TeamUndoStoreTests
    {
        [Fact]
        public void Token_e_monouso_e_associato_al_supervisore()
        {
            var supervisore = Guid.NewGuid();
            var store = new TeamUndoStore(() => DateTimeOffset.UtcNow);
            var snapshot = Snapshot();

            Assert.True(store.ProvaRegistra(supervisore, snapshot, out var token));
            Assert.False(string.IsNullOrWhiteSpace(token));
            Assert.False(store.ProvaAcquisisci(token, Guid.NewGuid(), out _));
            Assert.True(store.ProvaAcquisisci(token, supervisore, out var lease));
            Assert.Same(snapshot, lease.Snapshot);
            Assert.False(store.ProvaAcquisisci(token, supervisore, out _));

            store.Completa(lease);

            Assert.False(store.ProvaAcquisisci(token, supervisore, out _));
        }

        [Fact]
        public void Token_scaduto_non_puo_essere_acquisito()
        {
            var adesso = DateTimeOffset.UtcNow;
            var store = new TeamUndoStore(() => adesso);
            var supervisore = Guid.NewGuid();
            Assert.True(store.ProvaRegistra(supervisore, Snapshot(), out var token));
            var registrato = adesso;
            adesso = registrato.AddMilliseconds(TeamUndoStore.DurataToastMillisecondi);
            Assert.True(store.MillisecondiRimanenti(token, supervisore) > 0);
            Assert.True(store.ProvaAcquisisci(token, supervisore, out var lease));
            store.Rilascia(lease);
            adesso = registrato.AddMilliseconds(TeamUndoStore.DurataTokenMillisecondi);
            Assert.Equal(0, store.MillisecondiRimanenti(token, supervisore));

            Assert.False(store.ProvaAcquisisci(token, supervisore, out _));
        }

        [Fact]
        public void Nuova_operazione_sulle_stesse_entita_invalida_lo_snapshot_precedente()
        {
            var supervisore = Guid.NewGuid();
            var teamId = Guid.NewGuid();
            var store = new TeamUndoStore(() => DateTimeOffset.UtcNow);
            var prima = Snapshot(teamId);
            var dopo = Snapshot(teamId);
            Assert.True(store.ProvaRegistra(supervisore, prima, out var tokenPrima));
            Assert.True(store.ProvaRegistra(supervisore, dopo, out _));

            Assert.False(store.ProvaAcquisisci(tokenPrima, supervisore, out _));
        }

        private static TeamUndoSnapshot Snapshot(Guid? teamId = null) => new()
        {
            Tipo = TipoAnnullamentoTeam.Crea,
            TeamId = teamId ?? Guid.NewGuid(),
            Dopo = new TeamStatoSnapshot { Id = teamId ?? Guid.NewGuid(), Nome = "Team", CapogruppoId = Guid.NewGuid() }
        };
    }
}
