using System;
using System.Collections.Generic;
using System.Security.Claims;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.SignalR
{
    public static class GruppiHub
    {
        public const string Supervisori = "supervisori";
        public const string Capogruppi = "capogruppi";

        public static string Dipendente(Guid id) => $"dipendente-{id}";

        public static IReadOnlyList<string> Per(ClaimsPrincipal principal)
        {
            if (principal == null)
                return Array.Empty<string>();

            var ruolo = principal.FindFirst(ClaimTypes.Role)?.Value;
            if (ruolo == Profili.Supervisore)
                return new[] { Supervisori };
            if (ruolo == Profili.Capogruppo)
                return new[] { Capogruppi };
            if (ruolo == Profili.Dipendente
                && Guid.TryParse(principal.FindFirst(PortPlannerClaims.DipendenteId)?.Value, out var dipendenteId)
                && dipendenteId != Guid.Empty)
                return new[] { Dipendente(dipendenteId) };

            return Array.Empty<string>();
        }
    }
}
