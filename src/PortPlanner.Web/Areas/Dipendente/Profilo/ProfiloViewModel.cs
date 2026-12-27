using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Dipendente.Profilo
{
    public class ProfiloViewModel
    {
        private static readonly CultureInfo CulturaItaliana = CultureInfo.GetCultureInfo("it-IT");

        public ProfiloDTO Dati { get; set; } = new();
        public string Iniziali { get; set; } = string.Empty;
        public AssenzeDipendenteDTO Assenze { get; set; } = new();

        public bool AChiamata => Dati.TipoContratto == TipoContratto.AChiamata;

        public string EtichettaRuoli => string.Join(", ", Dati.Ruoli.Select(r => r.ToString()));

        public string EtichettaContratto => AChiamata
            ? "A chiamata"
            : $"Con contratto · {Dati.OreSettimanali} h";

        public string EtichettaPreferenze => Dati.Preferenze.Count == 0
            ? "Nessuna preferenza"
            : string.Join(", ", Dati.Preferenze.Select(EtichettaSlot));

        public string EtichettaSlot(Slot slot) => slot switch
        {
            Slot.Dalle0Alle6 => "0 – 6",
            Slot.Dalle6Alle12 => "6 – 12",
            Slot.Dalle12Alle18 => "12 – 18",
            Slot.Dalle18Alle24 => "18 – 24",
            _ => slot.ToString()
        };

        public string EtichettaTipoPatente(TipoPatente tipo) => tipo switch
        {
            TipoPatente.Gru => "Gru",
            TipoPatente.Muletto => "Muletto",
            _ => tipo.ToString()
        };

        public string EtichettaStatoPatente(StatoPatente stato) => stato switch
        {
            StatoPatente.Valida => "Valida",
            StatoPatente.InScadenza => "In scadenza",
            StatoPatente.Scaduta => "Scaduta",
            _ => stato.ToString()
        };

        public string ClasseStatoPatente(StatoPatente stato) => stato switch
        {
            StatoPatente.Valida => "pp-profilo-patente-valida",
            StatoPatente.InScadenza => "pp-profilo-patente-in-scadenza",
            StatoPatente.Scaduta => "pp-profilo-patente-scaduta",
            _ => "pp-profilo-patente-sconosciuta"
        };

        public string IconaStatoPatente(StatoPatente stato) => stato switch
        {
            StatoPatente.Valida => "fa-solid fa-circle-check",
            StatoPatente.InScadenza => "fa-solid fa-triangle-exclamation",
            StatoPatente.Scaduta => "fa-solid fa-circle-xmark",
            _ => "fa-solid fa-circle-question"
        };

        public string ScadenzaPatente(System.DateOnly scadenza) =>
            scadenza.ToString("dd/MM/yyyy", CulturaItaliana);
    }

    public class PreferenzeViewModel
    {
        [Display(Name = "Slot preferiti")]
        public List<Slot> Slot { get; set; } = new();

        public string NomeCompleto { get; set; } = string.Empty;
        public string Iniziali { get; set; } = string.Empty;
        public bool AChiamata { get; set; }

        public SalvaPreferenzeSlotCommand ToSalvaPreferenzeSlotCommand(Guid dipendenteId) => new()
        {
            DipendenteId = dipendenteId,
            Slot = Slot
        };
    }
}
