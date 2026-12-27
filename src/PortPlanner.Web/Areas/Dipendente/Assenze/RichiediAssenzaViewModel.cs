using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Web.Areas.Dipendente.Assenze
{
    // Dati giornalieri del form di richiesta, compreso il conteggio dei turni coinvolti.
    public class RichiediAssenzaViewModel
    {
        [Required]
        [Display(Name = "Tipo")]
        public TipoAssenza? Tipo { get; set; }

        [Required]
        [Display(Name = "Dal")]
        public DateOnly? Dal { get; set; }

        [Required]
        [Display(Name = "Al")]
        public DateOnly? Al { get; set; }

        [Display(Name = "Motivo")]
        public string Motivo { get; set; } = string.Empty;

        public int TurniCoinvolti { get; set; }

        public void SetRichiesta(DateOnly? dal, DateOnly? al, string tipo, string motivo)
        {
            var tipoValido = Enum.TryParse<TipoAssenza>(tipo, out var tipoParsed) && Enum.IsDefined(tipoParsed);
            Dal = dal;
            Al = al;
            Tipo = tipoValido ? tipoParsed : null;
            Motivo = motivo ?? string.Empty;
        }

        // Valida solo con Dal e Al valorizzati.
        public TurniCoinvoltiAssenzaQuery ToTurniCoinvoltiAssenzaQuery(Guid dipendenteId) => new()
        {
            DipendenteId = dipendenteId,
            Dal = Dal.Value,
            Al = Al.Value
        };

        // Valida solo dopo il controllo dei campi obbligatori.
        public RichiediAssenzaCommand ToRichiediAssenzaCommand(
            Guid dipendenteId, Guid richiedenteId, DateTimeOffset istante) => new()
        {
            DipendenteId = dipendenteId,
            Tipo = Tipo.Value,
            Dal = Dal.Value,
            Al = Al.Value,
            Motivo = Motivo,
            RichiedenteId = richiedenteId,
            Istante = istante
        };
    }
}
