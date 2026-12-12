using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PortPlanner.Infrastructure;
using PortPlanner.Services;

namespace PortPlanner.Tests
{
    /// <summary>
    /// Punto unico per aprire un <see cref="PortPlannerDbContext"/> InMemory isolato (un database per chiamata)
    /// e per la data «oggi» condivisa dai test.
    /// </summary>
    internal static class ContestoDiTest
    {
        /// <summary>Data fissa usata come «oggi» dai test.</summary>
        internal static readonly DateOnly Oggi = new(2026, 11, 17);

        /// <summary>Opzioni per un database InMemory nuovo, con gli eventuali interceptor.</summary>
        internal static DbContextOptions<PortPlannerDbContext> Opzioni(params IInterceptor[] interceptor)
        {
            var costruttore = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString());
            if (interceptor.Length > 0)
                costruttore.AddInterceptors(interceptor);
            return costruttore.Options;
        }

        /// <summary>Contesto su opzioni già esistenti: più contesti sullo stesso database, come fa una richiesta web.</summary>
        internal static PortPlannerDbContext Apri(DbContextOptions<PortPlannerDbContext> opzioni) => new(opzioni);

        /// <summary>Contesto senza dati.</summary>
        internal static PortPlannerDbContext Vuoto() => Apri(Opzioni());

        /// <summary>Contesto popolato dal seed, con le date relative a <paramref name="oggi"/> (di default <see cref="Oggi"/>).</summary>
        internal static PortPlannerDbContext ConSeed(DateOnly? oggi = null) => ConSeed(Opzioni(), oggi);

        /// <summary>Come <see cref="ConSeed(DateOnly?)"/>, ma su opzioni già esistenti.</summary>
        internal static PortPlannerDbContext ConSeed(DbContextOptions<PortPlannerDbContext> opzioni, DateOnly? oggi = null)
        {
            var contesto = Apri(opzioni);
            DataGenerator.Initialize(contesto, oggi ?? Oggi);
            return contesto;
        }
    }
}
