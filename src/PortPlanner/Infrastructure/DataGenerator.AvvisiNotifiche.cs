using System;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Avvisi;

namespace PortPlanner.Infrastructure
{
    // Seed di esempio per avvisi e notifiche, con date relative alla data di avvio.
    public partial class DataGenerator
    {
        private static void AggiungiAvvisiENotifiche(PortPlannerDbContext context, Organico organico, DateOnly oggi)
        {
            // Usa due destinatari e stati diversi per mostrare messaggi letti e non letti.
            var team = organico.Team.Values.Take(2).ToArray();
            var luisa = organico.Persone["Luisa Bianchi"];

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

            var persona = context.AssegnazioniPersone.Local.Single(p => p.Dipendente == luisa
                && p.AssegnazioneTeam.Data == oggi.AddDays(1) && p.AssegnazioneTeam.Slot == Slot.Dalle6Alle12);
            var turno = persona.AssegnazioneTeam;
            context.Notifiche.AddRange(
                NotificheService.PreparaNuovoTurno(persona.DipendenteId, turno.BarcaId, turno.Data, turno.Slot,
                    turno.Barca.Nome, turno.Barca.Sito.Nome, persona.AssegnatoIl.Value),
                new Notifica
                {
                    DipendenteId = organico.Persone["Elena Ricci"].Id,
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
