using System;
using System.Collections.Generic;
using System.Globalization;
using PortPlanner.Domain;
using PortPlanner.Services.Notifiche;

namespace PortPlanner.Web.Areas.Dipendente.Notifiche
{
    // Dati necessari alla vista delle notifiche del dipendente.
    public class IndexViewModel
    {
        private static readonly CultureInfo CulturaItaliana = CultureInfo.GetCultureInfo("it-IT");

        public string NomeCompleto { get; set; }
        public string Iniziali { get; set; }
        public bool AChiamata { get; set; }
        public DateOnly Oggi { get; set; }
        public bool SoloNonLetti { get; set; }
        public int TotaleNonLette { get; set; }
        public int TotaleTutte { get; set; }
        public List<NotificaDTO> Notifiche { get; set; } = new();

        public string FormattaIstante(DateTimeOffset istante)
        {
            var locale = istante.ToLocalTime();
            var data = DateOnly.FromDateTime(locale.Date);
            if (data == Oggi)
                return $"Oggi {locale:HH:mm}";
            if (data == Oggi.AddDays(-1))
                return $"Ieri {locale:HH:mm}";
            return locale.ToString("ddd d MMM HH:mm", CulturaItaliana);
        }

        public static string IconaPerTipo(TipoNotifica tipo) => tipo switch
        {
            TipoNotifica.NuovoTurno => "fa-regular fa-calendar",
            TipoNotifica.TurnoModificato => "fa-solid fa-arrows-rotate",
            TipoNotifica.TurnoRimosso => "fa-solid fa-ban",
            TipoNotifica.CorrezioneOre => "fa-regular fa-clock",
            TipoNotifica.AggiuntaAdAltroTeamPerSlot => "fa-solid fa-people-group",
            TipoNotifica.CambioTeam => "fa-solid fa-people-group",
            TipoNotifica.DisponibilitaNonInviata => "fa-regular fa-calendar-check",
            TipoNotifica.PatenteInScadenza => "fa-solid fa-triangle-exclamation",
            TipoNotifica.FerieApprovate => "fa-solid fa-sun",
            TipoNotifica.PermessoApprovato => "fa-solid fa-circle-check",
            TipoNotifica.FerieRifiutate => "fa-solid fa-circle-xmark",
            TipoNotifica.PermessoRifiutato => "fa-solid fa-circle-xmark",
            TipoNotifica.MalattiaRegistrata => "fa-solid fa-notes-medical",
            TipoNotifica.ContrattoCambiato => "fa-solid fa-file-contract",
            TipoNotifica.DecisioneAnnullata => "fa-solid fa-rotate-left",
            _ => "fa-regular fa-bell"
        };
    }

    // Snapshot monouso delle notifiche marcate come lette da poter ripristinare.
    public class RipristinaNotificheSnapshot
    {
        public Guid DipendenteId { get; set; }
        public List<Guid> NotificaIds { get; set; } = new();
    }
}
