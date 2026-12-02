using System;
using System.Collections.Generic;
using PortPlanner.Domain;
using PortPlanner.Services;

namespace PortPlanner.Infrastructure
{
    public partial class DataGenerator
    {
        private static void AggiungiDisponibilitaEPreferenze(
            PortPlannerDbContext context, Organico organico, DateOnly oggi)
        {
            var inizioSettimana = oggi.AddDays(-(((int)oggi.DayOfWeek + 6) % 7)).AddDays(7);
            var disponibilita = new List<DisponibilitaGiorno>();
            for (var giorno = 0; giorno < 7; giorno++)
            {
                disponibilita.Add(new DisponibilitaGiorno
                {
                    Dipendente = organico.Persone["Luigi Marini"],
                    Data = inizioSettimana.AddDays(giorno),
                    Disponibile = giorno is 0 or 1 or 3 or 4
                });
            }

            context.DisponibilitaGiorni.AddRange(disponibilita);
            context.PreferenzeSlot.AddRange(
                new PreferenzaSlot
                {
                    Dipendente = organico.Persone["Anna Conti"],
                    Slot = Slot.Dalle6Alle12
                },
                new PreferenzaSlot
                {
                    Dipendente = organico.Persone["Anna Conti"],
                    Slot = Slot.Dalle12Alle18
                },
                new PreferenzaSlot
                {
                    Dipendente = organico.Persone["Sara Fontana"],
                    Slot = Slot.Dalle18Alle24
                });
        }
    }
}
