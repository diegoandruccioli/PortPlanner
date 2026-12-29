using System;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class LavoratoreEditViewModel
    {
        [Display(Name = "Lavoratore")]
        public Guid? Id { get; set; }

        // Solo per la pagina: lo scrive il controller.
        [Display(Name = "Team")]
        public string Team { get; set; }

        [Display(Name = "Nome")]
        [Required(ErrorMessage = "Il nome è obbligatorio.")]
        public string Nome { get; set; }

        [Display(Name = "Cognome")]
        [Required(ErrorMessage = "Il cognome è obbligatorio.")]
        public string Cognome { get; set; }

        [Display(Name = "Email di accesso")]
        [Required(ErrorMessage = "Inserisci un indirizzo email valido.")]
        [EmailAddress(ErrorMessage = "Inserisci un indirizzo email valido.")]
        public string Email { get; set; }

        [Display(Name = "Telefono")]
        public string Telefono { get; set; }

        [Display(Name = "Tipo di contratto")]
        public TipoContratto? TipoContratto { get; set; }

        [Display(Name = "Data di assunzione")]
        public DateOnly? DataAssunzione { get; set; }

        [Display(Name = "Ore settimanali")]
        public int? OreSettimanali { get; set; }

        [Display(Name = "Ruolo principale")]
        [Required(ErrorMessage = "Seleziona almeno un ruolo.")]
        public Ruolo? RuoloPrincipale { get; set; }

        [Display(Name = "Ruoli aggiuntivi")]
        public Ruolo[] RuoliAggiuntivi { get; set; } = Array.Empty<Ruolo>();

        [Display(Name = "Scadenza Gru")]
        public DateOnly? Gru { get; set; }

        [Display(Name = "Scadenza Muletto")]
        public DateOnly? Muletto { get; set; }

        [Display(Name = "Versione")]
        public string Versione { get; set; }

        [Display(Name = "Preferenze di slot")]
        public Slot[] Preferenze { get; set; } = Array.Empty<Slot>();

        // Solo per la pagina di modifica: lo scrive il controller.
        [ValidateNever]
        public DisponibilitaLavoratoreViewModel Disponibilita { get; set; }

        public void SetLavoratore(DatiLavoratore dati)
        {
            Nome = dati.Nome;
            Cognome = dati.Cognome;
            Email = dati.Email;
            Telefono = dati.Telefono;
            TipoContratto = dati.TipoContratto;
            DataAssunzione = dati.DataAssunzione;
            OreSettimanali = dati.OreSettimanali;
            RuoloPrincipale = dati.RuoloPrincipale;
            RuoliAggiuntivi = dati.RuoliAggiuntivi;
            Gru = dati.Gru;
            Muletto = dati.Muletto;
            Versione = dati.Versione;
            Preferenze = dati.Preferenze;
        }

        public SalvaLavoratoreCommand ToSalvaLavoratoreCommand(DateOnly oggi) => new()
        {
            DipendenteId = Id,
            Dati = new DatiLavoratore
            {
                Nome = Nome,
                Cognome = Cognome,
                Email = Email,
                Telefono = Telefono,
                TipoContratto = TipoContratto,
                DataAssunzione = DataAssunzione,
                OreSettimanali = OreSettimanali,
                RuoloPrincipale = RuoloPrincipale,
                RuoliAggiuntivi = RuoliAggiuntivi,
                Gru = Gru,
                Muletto = Muletto,
                Versione = Versione,
                Preferenze = Preferenze
            },
            Oggi = oggi
        };
    }
}
