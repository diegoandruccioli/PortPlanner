namespace PortPlanner.Domain
{
    // Il tipo di regola contrattuale a cui si riferisce un avviso. Le regole nuove si aggiungono in fondo.
    public enum TipoAvviso
    {
        // Meno di 11 ore tra la fine di un blocco di lavoro e l'inizio del successivo.
        RiposoGiornaliero = 0,

        // Due o più slot di fila (12 ore o più di lavoro continuo), anche a cavallo di mezzanotte.
        TurniConsecutivi = 1,

        // Più ore nella settimana (lunedì-domenica) di quelle previste dal contratto.
        OreSettimanali = 2,

        // Straordinari dell'anno oltre il limite: 300 h con 36 ore, 250 h con 38.
        StraordinariAnnui = 3,

        // Meno di 2 riposi in 14 giorni, oppure più di 10 giorni di lavoro di fila.
        RiposoSettimanale = 4,

        // Chi lavora di notte supera in media le 8 ore nelle 24.
        LavoroNotturno = 5,

        // A chiamata: più di un turno nello stesso giorno.
        UnTurnoAlGiorno = 6,

        // A chiamata: il giorno del turno non è tra quelli in cui ha dichiarato di essere disponibile.
        DisponibilitaNonDichiarata = 7,

        // A chiamata: il turno inizia tra meno di 24 ore da quando viene assegnato.
        PreavvisoBreve = 8,

        // Ferie, permesso o malattia approvati nel giorno del turno. Gravità forte.
        Assenza = 9,

        // Contratto scaduto o non ancora iniziato nel giorno del turno. Gravità forte.
        ContrattoNonValido = 10
    }
}
