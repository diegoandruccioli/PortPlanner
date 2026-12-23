using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Infrastructure
{
    // Una voce della barra laterale: porta all'azione indicata (rotta tipizzata, area compresa).
    // Le voci con lo stesso Gruppo stanno di seguito, sotto un'intestazione; senza gruppo non c'è intestazione.
    public record VoceMenu(string Testo, IActionResult Azione, string Icona, string Gruppo = null, string Ancora = null);

    // Il menu di ogni profilo, nell'ordine delle specifiche.
    public static class VociMenu
    {
        private static readonly VoceMenu[] Supervisore =
        {
            new("Home", Pagina(MVC.Supervisore.Home.Index()), "fa-house"),
            new("Pianificazione", Pagina(MVC.Supervisore.Pianificazione.Index()), "fa-calendar-days"),
            new("Team", Pagina(MVC.Supervisore.Team.Index()), "fa-users"),
            new("Richieste", Pagina(MVC.Supervisore.Richieste.Index()), "fa-envelope"),
            new("Utenti", Pagina(MVC.Supervisore.Utenti.Index()), "fa-user"),
            new("Ore", Pagina(MVC.Supervisore.Ore.Index()), "fa-clock"),
            new("Assenze", Pagina(MVC.Supervisore.Assenze.Index()), "fa-calendar-xmark"),
        };

        // Il capogruppo è anche un lavoratore: le pagine personali stanno nel gruppo «Per me».
        private const string PerMe = "Per me";

        private static readonly VoceMenu[] Capogruppo =
        {
            new("Home", Pagina(MVC.Capogruppo.Home.Index()), "fa-house"),
            new("Pianificazione", Pagina(MVC.Capogruppo.Pianificazione.Index()), "fa-calendar-days"),
            new("Team", Pagina(MVC.Capogruppo.Team.Index()), "fa-users"),
            new("Richieste", Pagina(MVC.Capogruppo.Richieste.Index()), "fa-envelope"),
            new("Utenti", Pagina(MVC.Capogruppo.Utenti.Index()), "fa-user"),
            new("Avvisi", Pagina(MVC.Capogruppo.Avvisi.Index()), "fa-bell"),
            new("I miei turni", Pagina(MVC.Capogruppo.PerMe.Index()), "fa-calendar-check", PerMe, "turni"),
            new("Le mie ore", Pagina(MVC.Capogruppo.PerMe.Index()), "fa-clock", PerMe, "ore"),
            new("Le mie assenze", Pagina(MVC.Capogruppo.PerMe.Index()), "fa-calendar-xmark", PerMe, "assenze"),
            new("Profilo", Pagina(MVC.Capogruppo.PerMe.Index()), "fa-id-card", PerMe, "profilo"),
        };

        // Le azioni senza parametri sono già un IActionResult; quelle con parametri opzionali sono un Task già completato.
        private static IActionResult Pagina(IActionResult azione) => azione;
        private static IActionResult Pagina(Task<IActionResult> azione) => azione.GetAwaiter().GetResult();

        // Il Dipendente non ha la barra laterale: il suo menu è quello dell'app mobile.
        public static IReadOnlyList<VoceMenu> Per(Profilo profilo) => profilo switch
        {
            Profilo.Supervisore => Supervisore,
            Profilo.Capogruppo => Capogruppo,
            _ => Array.Empty<VoceMenu>(),
        };
    }
}
