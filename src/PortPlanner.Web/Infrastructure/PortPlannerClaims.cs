using System.Collections.Generic;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Infrastructure
{
    // Nomi dei claim che mettiamo nel cookie al login, oltre a quelli standard
    // (NameIdentifier, Email, Name e Role, che contiene il profilo).
    public static class PortPlannerClaims
    {
        // Vuoto per il Supervisore, che non è un lavoratore.
        public const string DipendenteId = "PortPlanner.DipendenteId";

        // Presente solo per chi ha un team.
        public const string TeamId = "PortPlanner.TeamId";

        public const string TeamNome = "PortPlanner.TeamNome";

        // Quello che il cookie dice di chi è collegato: lo usano il login e il controllo a ogni richiesta.
        public static ClaimsPrincipal CreaPrincipale(UtenteAutenticatoDTO utente)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, utente.Id.ToString()),
                new(ClaimTypes.Email, utente.Email),
                new(ClaimTypes.Name, utente.NomeCompleto),
                new(ClaimTypes.Role, utente.Profilo.ToString())
            };

            if (utente.DipendenteId.HasValue)
                claims.Add(new Claim(DipendenteId, utente.DipendenteId.Value.ToString()));

            if (utente.TeamId.HasValue)
                claims.Add(new Claim(TeamId, utente.TeamId.Value.ToString()));

            if (utente.TeamNome != null)
                claims.Add(new Claim(TeamNome, utente.TeamNome));

            return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
        }
    }
}
