using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.GestioneTeam;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class TeamEditViewModel
    {
        public Guid? Id { get; set; }

        [Display(Name = "Nome del team")]
        public string Nome { get; set; }

        [Display(Name = "Capogruppo")]
        public Guid? CapogruppoId { get; set; }

        public CreaTeamCommand ToCreaTeamCommand() => new()
        {
            Nome = Nome,
            CapogruppoId = CapogruppoId ?? Guid.Empty
        };

        public ModificaTeamCommand ToModificaTeamCommand() => new()
        {
            TeamId = Id ?? Guid.Empty,
            Nome = Nome,
            CapogruppoId = CapogruppoId ?? Guid.Empty
        };
    }
}
