using System;
using System.Threading;
using System.Threading.Tasks;

namespace PortPlanner.Services.GestioneTeam
{
    // Serializza le scritture che possono cambiare un team o le sue richieste nello store InMemory.
    public sealed class TeamMutationGate
    {
        private readonly SemaphoreSlim _semaphore = new(1, 1);
        public static TeamMutationGate Shared { get; } = new();

        public async Task<IDisposable> EntraAsync()
        {
            await _semaphore.WaitAsync();
            return new Uscita(_semaphore);
        }

        private sealed class Uscita : IDisposable
        {
            private SemaphoreSlim _semaphore;

            public Uscita(SemaphoreSlim semaphore) => _semaphore = semaphore;

            public void Dispose() => Interlocked.Exchange(ref _semaphore, null)?.Release();
        }
    }
}
