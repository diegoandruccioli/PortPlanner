namespace PortPlanner.Domain
{
    // Gli stati distinguono le decisioni esplicite dalle richieste ritirate o scadute automaticamente.
    public enum StatoRichiesta
    {
        InAttesa = 0,
        Accettata = 1,
        Rifiutata = 2,
        Scaduta = 3,
        Ritirata = 4,
        Annullata = 5
    }
}
