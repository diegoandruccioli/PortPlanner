using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.GestioneTeam
{
    // Serializza le scritture su team, richieste e slot nello store InMemory.
    public sealed partial class TeamMutationGate
    {
        private readonly SemaphoreSlim _semaphore = new(1, 1);
        private readonly Dictionary<ChiaveSlot, long> _versioniSlot = new();
        private readonly Dictionary<Guid, long> _versioniGestioneBarca = new();
        private readonly Dictionary<Guid, long> _versioniAppartenenza = new();
        private readonly Dictionary<Guid, Guid> _versioniAnagrafica = new();

        private TeamMutationGate() { }

        internal long VersioneGestioneBarca(Guid barcaId) => _versioniGestioneBarca.GetValueOrDefault(barcaId);

        internal void RegistraGestioneBarca(Guid barcaId) =>
            _versioniGestioneBarca[barcaId] = VersioneGestioneBarca(barcaId) + 1;

        internal Guid VersioneAnagrafica(Guid id) =>
            _versioniAnagrafica.TryGetValue(id, out var versione) ? versione : Guid.Empty;

        internal void RegistraAnagrafica(Guid id) => _versioniAnagrafica[id] = Guid.NewGuid();

        internal void DimenticaAnagrafica(Guid id) => _versioniAnagrafica.Remove(id);

        internal long VersioneAppartenenza(Guid dipendenteId) => _versioniAppartenenza.GetValueOrDefault(dipendenteId);

        internal long RegistraAppartenenza(Guid dipendenteId) =>
            _versioniAppartenenza[dipendenteId] = VersioneAppartenenza(dipendenteId) + 1;

        public static TeamMutationGate Shared { get; } = new();

        public async Task<IDisposable> EntraAsync()
        {
            await _semaphore.WaitAsync();
            return new Uscita(_semaphore);
        }

        // Lettura e aggiornamento avvengono durante la stessa acquisizione usata per salvare lo slot.
        internal long VersioneSlot(Guid barcaId, DateOnly data, Slot slot) =>
            VersioneSlot(new ChiaveSlot(barcaId, data, slot));

        private long VersioneSlot(ChiaveSlot slot) =>
            _versioniSlot.TryGetValue(slot, out var versione) ? versione : 0;

        private void RegistraMutazioneSlot(ChiaveSlot slot) =>
            _versioniSlot[slot] = VersioneSlot(slot) + 1;

        private sealed class Uscita : IDisposable
        {
            private SemaphoreSlim _semaphore;

            public Uscita(SemaphoreSlim semaphore) => _semaphore = semaphore;

            public void Dispose() => Interlocked.Exchange(ref _semaphore, null)?.Release();
        }
    }
}
