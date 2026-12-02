using System;
using PortPlanner.Web.Infrastructure;
using Xunit;

namespace PortPlanner.Tests
{
    public class OrologioTests
    {
        [Theory]
        [InlineData("2026-12-01T22:59:00+00:00", "2026-12-01")]
        [InlineData("2026-12-01T23:00:00+00:00", "2026-12-02")]
        [InlineData("2026-07-01T21:59:00+00:00", "2026-07-01")]
        [InlineData("2026-07-01T22:00:00+00:00", "2026-07-02")]
        public void Il_giorno_cambia_a_mezzanotte_di_Roma_anche_con_il_server_in_UTC(string istante, string atteso)
        {
            Assert.Equal(DateOnly.Parse(atteso), Orologio.OggiAl(DateTimeOffset.Parse(istante)));
        }
    }
}
