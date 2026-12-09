namespace PortPlanner.Domain
{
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
