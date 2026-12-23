using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Infrastructure
{
    public partial class DataGenerator
    {
        private static void AggiungiDisponibilitaEPreferenze(
            PortPlannerDbContext context, Organico organico, List<Sito> siti, DateOnly oggi)
        {
            var luigi = organico.Persone["Luigi Marini"];

            // Luigi ha dichiarato di essere disponibile nei giorni in cui il seed gli assegna un turno: senza,
            // la demo mostrerebbe a ogni suo turno l'avviso «disponibilità non dichiarata».
            var giorniDiTurno = siti
                .SelectMany(s => s.Barche)
                .SelectMany(b => b.AssegnazioniTeam)
                .Where(a => a.Persone.Any(p => p.Dipendente == luigi))
                .Select(a => a.Data)
                .ToHashSet();

            // La settimana dopo questa ha il giro di esempio (lun, mar, gio, ven), con la domenica e gli altri
            // giorni non disponibili.
            var inizioSettimana = oggi.InizioSettimana().AddDays(7);
            var disponibilita = new List<DisponibilitaGiorno>();
            for (var giorno = 0; giorno < 7; giorno++)
            {
                var data = inizioSettimana.AddDays(giorno);
                disponibilita.Add(new DisponibilitaGiorno
                {
                    Dipendente = luigi,
                    Data = data,
                    Disponibile = giorno is 0 or 1 or 3 or 4 || giorniDiTurno.Contains(data)
                });
            }

            disponibilita.AddRange(giorniDiTurno
                .Where(data => data < inizioSettimana || data >= inizioSettimana.AddDays(7))
                .OrderBy(data => data)
                .Select(data => new DisponibilitaGiorno { Dipendente = luigi, Data = data, Disponibile = true }));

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
