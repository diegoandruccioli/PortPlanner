using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class TeamAppartenenzaViewModel
    {
        [Display(Name = "Lavoratore")]
        public Guid DipendenteId { get; set; }

        [Display(Name = "Team di provenienza")]
        public Guid? ProvenienzaId { get; set; }

        [Display(Name = "Team di destinazione")]
        public Guid? DestinazioneId { get; set; }

        [Display(Name = "Nuovo capogruppo")]
        public Guid? NuovoCapogruppoId { get; set; }

        [Display(Name = "Sezione")]
        public Ruolo? RuoloSezione { get; set; }

        [Display(Name = "Versione del team di provenienza")]
        public Guid? VersioneProvenienza { get; set; }

        [Display(Name = "Versione del team di destinazione")]
        public Guid? VersioneDestinazione { get; set; }

        [Display(Name = "Confermata")]
        public bool Confermata { get; set; }

        public ModificaAppartenenzaTeamCommand ToModificaAppartenenzaTeamCommand(string mittente, DateTimeOffset istante) => new()
        {
            DipendenteId = DipendenteId,
            ProvenienzaId = ProvenienzaId,
            DestinazioneId = DestinazioneId,
            NuovoCapogruppoId = NuovoCapogruppoId,
            RuoloSezione = RuoloSezione,
            VersioneProvenienza = VersioneProvenienza,
            VersioneDestinazione = VersioneDestinazione,
            Confermata = Confermata,
            Mittente = mittente,
            Istante = istante
        };
    }
}
