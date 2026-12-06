using System;
using Microsoft.EntityFrameworkCore;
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

        /// <summary>Contesto senza dati.</summary>
        internal static PortPlannerDbContext Vuoto()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            return new PortPlannerDbContext(options);
        }

        /// <summary>Contesto popolato dal seed, con le date relative a <paramref name="oggi"/> (di default <see cref="Oggi"/>).</summary>
        internal static PortPlannerDbContext ConSeed(DateOnly? oggi = null)
        {
            var contesto = Vuoto();
            DataGenerator.Initialize(contesto, oggi ?? Oggi);
            return contesto;
        }
    }
}
