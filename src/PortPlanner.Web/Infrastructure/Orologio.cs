using System;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Web.Infrastructure
{
    // Il giorno e l'ora che valgono per il porto: lo stesso fuso delle richieste, qualunque sia quello del server.
    public static class Orologio
    {
        // L'istante di adesso.
        public static DateTimeOffset Adesso => DateTimeOffset.UtcNow;

        // La data di oggi per chi lavora al porto.
        public static DateOnly Oggi => OggiAl(Adesso);

        public static DateOnly OggiAl(DateTimeOffset istante) =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(istante, RichiesteTempo.FusoOrario).DateTime);
    }
}
