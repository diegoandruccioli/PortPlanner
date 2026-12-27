using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class CambioContrattoViewModel
    {
        [Display(Name = "Lavoratore")]
        public Guid Id { get; set; }

        [Display(Name = "Nuovo contratto")]
        public TipoContratto NuovoTipo { get; set; }

        [Display(Name = "Ore settimanali")]
        public int? OreSettimanali { get; set; }

        [Display(Name = "Versione")]
        public string Versione { get; set; }

        public CambiaContrattoCommand ToCambiaContrattoCommand(DateOnly oggi, DateTimeOffset istante, string mittente) => new()
        {
            DipendenteId = Id,
            NuovoTipo = NuovoTipo,
            OreSettimanali = OreSettimanali,
            Versione = Versione,
            Oggi = oggi,
            Istante = istante,
            Mittente = mittente
        };
    }
}
