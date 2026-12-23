using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class TeamIndexViewModel
    {
        public List<TeamElencoDTO> Teams { get; set; } = new();
        public List<TeamPersonaDisponibileDTO> PersoneSenzaTeam { get; set; } = new();
        public List<CandidatoMembroDTO> CandidatiMembri { get; set; } = new();
        public Guid? TeamSelezionatoId { get; set; }
        public string ToastAnnullabile { get; set; }
        public string TokenAnnullamento { get; set; }
        public int DurataResiduaToken { get; set; }
        public TeamElencoDTO TeamSelezionato => Teams.SingleOrDefault(t => t.Id == TeamSelezionatoId);
        public List<Ruolo> Ruoli { get; } = Enum.GetValues<Ruolo>().ToList();
    }
}
