using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Infrastructure
{
    // Una voce della barra laterale: porta all'azione indicata (rotta tipizzata, area compresa).
    // Le voci con lo stesso Gruppo stanno di seguito, sotto un'intestazione; senza gruppo non c'è intestazione.
    public class VoceMenu
    {
        public string Testo { get; set; }
        public IActionResult Azione { get; set; }
        public string Icona { get; set; }
        public string Gruppo { get; set; }
        public string Ancora { get; set; }
    }

    // Il menu di ogni profilo, nell'ordine delle specifiche.
    public static class VociMenu
    {
        private static readonly VoceMenu[] Supervisore =
        {
            new() { Testo = "Home", Azione = Pagina(MVC.Supervisore.Home.Index()), Icona = "fa-house" },
            new() { Testo = "Pianificazione", Azione = Pagina(MVC.Supervisore.Pianificazione.Index()),
                Icona = "fa-calendar-days" },
            new() { Testo = "Team", Azione = Pagina(MVC.Supervisore.Team.Index()), Icona = "fa-users" },
            new() { Testo = "Richieste", Azione = Pagina(MVC.Supervisore.Richieste.Index()), Icona = "fa-envelope" },
            new() { Testo = "Utenti", Azione = Pagina(MVC.Supervisore.Utenti.Index()), Icona = "fa-user" },
            new() { Testo = "Ore", Azione = Pagina(MVC.Supervisore.Ore.Index()), Icona = "fa-clock" },
            new() { Testo = "Assenze", Azione = Pagina(MVC.Supervisore.Assenze.Index()), Icona = "fa-calendar-xmark" },
        };

        // Il capogruppo è anche un lavoratore: le pagine personali stanno nel gruppo «Per me».
        private const string PerMe = "Per me";

        private static readonly VoceMenu[] Capogruppo =
        {
            new() { Testo = "Home", Azione = Pagina(MVC.Capogruppo.Home.Index()), Icona = "fa-house" },
            new() { Testo = "Pianificazione", Azione = Pagina(MVC.Capogruppo.Pianificazione.Index()),
                Icona = "fa-calendar-days" },
            new() { Testo = "Team", Azione = Pagina(MVC.Capogruppo.Team.Index()), Icona = "fa-users" },
            new() { Testo = "Richieste", Azione = Pagina(MVC.Capogruppo.Richieste.Index()), Icona = "fa-envelope" },
            new() { Testo = "Utenti", Azione = Pagina(MVC.Capogruppo.Utenti.Index()), Icona = "fa-user" },
            new() { Testo = "Avvisi", Azione = Pagina(MVC.Capogruppo.Avvisi.Index()), Icona = "fa-bell" },
            new() { Testo = "I miei turni", Azione = Pagina(MVC.Capogruppo.PerMe.Index()), Icona = "fa-calendar-check",
                Gruppo = PerMe, Ancora = "turni" },
            new() { Testo = "Le mie ore", Azione = Pagina(MVC.Capogruppo.PerMe.Index()), Icona = "fa-clock",
                Gruppo = PerMe, Ancora = "ore" },
            new() { Testo = "Le mie assenze", Azione = Pagina(MVC.Capogruppo.PerMe.Index()), Icona = "fa-calendar-xmark",
                Gruppo = PerMe, Ancora = "assenze" },
            new() { Testo = "Profilo", Azione = Pagina(MVC.Capogruppo.PerMe.Index()), Icona = "fa-id-card",
                Gruppo = PerMe, Ancora = "profilo" },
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
