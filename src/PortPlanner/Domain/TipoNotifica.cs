namespace PortPlanner.Domain
{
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
