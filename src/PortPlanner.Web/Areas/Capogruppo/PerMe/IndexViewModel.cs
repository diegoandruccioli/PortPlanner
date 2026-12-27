using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Web.Areas.Dipendente.Assenze;
using PortPlanner.Web.Areas.Dipendente.Profilo;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Raccoglie i turni, il profilo e le preferenze del capogruppo.
    public class IndexViewModel
    {
        public TurniDipendenteDTO Turni { get; set; } = new();
        public ProfiloViewModel Profilo { get; set; } = new();
        public AssenzeDipendenteDTO Assenze { get; set; } = new();

        // Senza new() e senza validazione: il form delle preferenze non manda la richiesta.
        [ValidateNever]
        public RichiediAssenzaViewModel Richiesta { get; set; }

        public List<Slot> Slot { get; set; } = new();
        public IReadOnlyList<Slot> SlotDisponibili { get; } = Enum.GetValues<Slot>();

        public string EtichettaSlot(Slot slot) => Profilo.EtichettaSlot(slot);

        public SalvaPreferenzeSlotCommand ToSalvaPreferenzeSlotCommand(Guid dipendenteId) => new()
        {
            DipendenteId = dipendenteId,
            Slot = Slot
        };

        public static IndexViewModel Crea(TurniDipendenteDTO turni, ProfiloDTO profilo, string iniziali) => new()
        {
            Turni = turni,
            Profilo = new ProfiloViewModel { Dati = profilo, Iniziali = iniziali },
            Slot = profilo.Preferenze.ToList()
        };
    }
}
