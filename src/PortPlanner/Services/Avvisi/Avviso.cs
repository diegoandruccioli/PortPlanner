using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Avvisi
{
    // Un messaggio informativo destinato al capogruppo.
    public class Avviso
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }
        public Guid CapogruppoId { get; set; }
        public Dipendente Capogruppo { get; set; }
        public TipoAvvisoInformativo Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Mittente { get; set; }
        public string Link { get; set; }
        public bool Letto { get; set; }
        public Guid? DecisioneRichiestaId { get; set; }
        public DateTimeOffset Data { get; set; }
    }

    // Il tipo di avviso informativo del capogruppo, distinto dagli avvisi contrattuali.
    public enum TipoAvvisoInformativo
    {
        TeamInseritoInBarcaGestita = 0,
        SlotSegnatoNonLavorativo = 1,
        MembroSpostatoNelTeam = 2,
        MembroRimossoDalTeam = 3,
        CambioTeamGestore = 4,
        VincoloContrattualeViolato = 5,
        MembroAssegnatoAdAltroTeamPerSlot = 6,
        AssenzaConTurniDaCoprire = 7,
        EsitoRichiesta = 8,
        CambioContratto = 9,
        MembroAggiuntoAlTeam = 10,
        TeamGestoreAssegnato = 11,
        TeamGestoreRimosso = 12
    }
}
