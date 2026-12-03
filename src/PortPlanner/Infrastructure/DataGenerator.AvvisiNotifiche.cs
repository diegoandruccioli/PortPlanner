using System;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services;

namespace PortPlanner.Infrastructure
{
    // Seed di esempio per avvisi e notifiche, con date relative alla data di avvio.
    public partial class DataGenerator
    {
        private static void AggiungiAvvisiENotifiche(PortPlannerDbContext context, Organico organico, DateOnly oggi)
        {
            // Usa due destinatari e stati diversi per mostrare messaggi letti e non letti.
            var team = organico.Team.Values.Take(2).ToArray();
            var persone = organico.Persone.Values.Take(2).ToArray();

            context.Avvisi.AddRange(
                new Avviso
                {
                    CapogruppoId = team[0].CapogruppoId.Value,
                    Tipo = TipoAvvisoInformativo.TeamInseritoInBarcaGestita,
                    Titolo = "Team inserito in barca gestita",
                    Dettaglio = "Il supervisore ha inserito un team in uno slot.",
                    Data = IstanteSeed(oggi, -1)
                },
                new Avviso
                {
                    CapogruppoId = team[1].CapogruppoId.Value,
                    Tipo = TipoAvvisoInformativo.SlotSegnatoNonLavorativo,
                    Titolo = "Slot segnato non lavorativo",
                    Data = IstanteSeed(oggi, -2),
                    Letto = true
                });

            context.Notifiche.AddRange(
                new Notifica
                {
                    DipendenteId = persone[0].Id,
                    Tipo = TipoNotifica.NuovoTurno,
                    Titolo = "Nuovo turno assegnato",
                    Dettaglio = "È stato assegnato un nuovo turno.",
                    Data = IstanteSeed(oggi, -1)
                },
                new Notifica
                {
                    DipendenteId = persone[1].Id,
                    Tipo = TipoNotifica.CambioTeam,
                    Titolo = "Cambio team",
                    Data = IstanteSeed(oggi, -2),
                    Letto = true
                });
        }

        // Calcola le date dal parametro del seed e non consulta l'orologio.
        private static DateTimeOffset IstanteSeed(DateOnly oggi, int giorni) =>
            new(oggi.AddDays(giorni).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
    }
}
