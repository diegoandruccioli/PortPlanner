using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Notifiche
{
    // Un messaggio informativo destinato al dipendente.
    public class Notifica
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }
        public Guid DipendenteId { get; set; }
        public Dipendente Dipendente { get; set; }
        public TipoNotifica Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Link { get; set; }
        public bool Letto { get; set; }
        public DateTimeOffset Data { get; set; }

        // Solo per le notifiche di ingresso. Data coincide con l'istante di assegnazione.
        public Guid? DecisioneRichiestaId { get; set; }
        public Guid? BarcaTurnoId { get; set; }
        public DateOnly? GiornoTurno { get; set; }
        public Slot? SlotTurno { get; set; }
    }

    // Il tipo di notifica personale del dipendente.
    public enum TipoNotifica
    {
        NuovoTurno = 0,
        TurnoModificato = 1,
        TurnoRimosso = 2,
        CorrezioneOre = 3,
        AggiuntaAdAltroTeamPerSlot = 4,
        CambioTeam = 5,
        DisponibilitaNonInviata = 6,
        PatenteInScadenza = 7,
        FerieApprovate = 8,
        PermessoRifiutato = 9,
        MalattiaRegistrata = 10,
        ContrattoCambiato = 11,
        PermessoApprovato = 12,
        FerieRifiutate = 13,
        DecisioneAnnullata = 14
    }
}
