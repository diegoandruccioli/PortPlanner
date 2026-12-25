using System;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;

namespace PortPlanner.Infrastructure
{
    // Il calcolo dell'inizio usa il fuso locale per rispettare l'ora legale dello slot.
    public static class RichiesteTempo
    {
        // Il fuso in cui si contano i giorni e le ore del porto.
        public static TimeZoneInfo FusoOrario { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome");

        // La data del porto in un dato istante.
        public static DateOnly OggiAl(DateTimeOffset istante) =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(istante, FusoOrario).DateTime);

        public static DateTimeOffset InizioSlot(DateOnly data, Slot slot)
        {
            var oraLocale = data.ToDateTime(TimeOnly.FromTimeSpan(TimeSpan.FromHours(slot.OraInizio())));
            return DaOrarioLocale(oraLocale);
        }

        public static DateTimeOffset FineSlot(DateOnly data, Slot slot)
        {
            var oraLocale = data.ToDateTime(TimeOnly.MinValue).AddHours(slot.OraFine());
            return DaOrarioLocale(oraLocale);
        }

        private static DateTimeOffset DaOrarioLocale(DateTime oraLocale)
        {
            var oraSenzaFuso = DateTime.SpecifyKind(oraLocale, DateTimeKind.Unspecified);
            var utc = TimeZoneInfo.ConvertTimeToUtc(oraSenzaFuso, FusoOrario);
            return new DateTimeOffset(utc, TimeSpan.Zero);
        }

        public static bool DeveScadere(Richiesta richiesta, DateTimeOffset istante) =>
            richiesta.Stato == StatoRichiesta.InAttesa
            && InizioSlot(richiesta.Data, richiesta.Slot) <= istante;

        public static bool BloccaEliminazioneTeam(Richiesta richiesta, DateTimeOffset istante) =>
            (richiesta.Stato is StatoRichiesta.InAttesa or StatoRichiesta.Accettata or StatoRichiesta.Rifiutata)
            && InizioSlot(richiesta.Data, richiesta.Slot) > istante;
    }
}
