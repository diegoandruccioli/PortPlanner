using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Domain;

namespace PortPlanner.Infrastructure
{
    public partial class DataGenerator
    {
        private static List<Richiesta> CreaRichieste(Organico organico, List<Sito> siti, DateOnly oggi)
        {
            var barca = siti.SelectMany(s => s.Barche).Single(b => b.Nome == "Barca A");
            var persona = organico.Persone["Elena Ricci"];
            var teamRichiedente = organico.Team["Team 2"];

            return new List<Richiesta>
            {
                new()
                {
                    Dipendente = persona,
                    Barca = barca,
                    Data = oggi.AddDays(2),
                    Slot = Slot.Dalle12Alle18,
                    Ruolo = Ruolo.Muletista,
                    TeamRichiedente = teamRichiedente,
                    Richiedente = organico.Persone["Anna Conti"].Utente,
                    Destinatario = organico.Team["Team 1"].Capogruppo.Utente,
                    Stato = StatoRichiesta.InAttesa
                }
            };
        }
    }
}
