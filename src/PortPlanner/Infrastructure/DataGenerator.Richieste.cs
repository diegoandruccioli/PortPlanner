using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Infrastructure
{
    public partial class DataGenerator
    {
        private static List<Richiesta> CreaRichieste(Organico organico, List<Sito> siti, DateOnly oggi)
        {
            var barca = siti.SelectMany(s => s.Barche).Single(b => b.Nome == "Barca A");
            var team1 = organico.Team["Team 1"];
            var team2 = organico.Team["Team 2"];
            var team3 = organico.Team["Team 3"];
            var assegnazioneAccettata = barca.AssegnazioniTeam.Single(a =>
                a.TeamId == team2.Id
                && a.Data == oggi.AddDays(3)
                && a.Slot == Slot.Dalle6Alle12);
            var dataAccettata = oggi.AddDays(3);
            var accettataIl = RichiesteTempo.InizioSlot(dataAccettata, Slot.Dalle6Alle12).AddHours(-1);
            var dataScaduta = oggi;
            var dataAnnullata = oggi.AddDays(4);

            return new List<Richiesta>
            {
                new()
                {
                    Dipendente = organico.Persone["Elena Ricci"],
                    Barca = barca,
                    Data = oggi.AddDays(2),
                    Slot = Slot.Dalle12Alle18,
                    Ruolo = Ruolo.Muletista,
                    TeamRichiedente = team2,
                    Richiedente = organico.Persone["Anna Conti"].Utente,
                    Destinatario = team1.Capogruppo.Utente,
                    Stato = StatoRichiesta.InAttesa
                },
                new()
                {
                    Dipendente = organico.Persone["Davide Longo"],
                    Barca = barca,
                    Data = dataAccettata,
                    Slot = Slot.Dalle6Alle12,
                    Ruolo = Ruolo.Operaio,
                    TeamRichiedente = team2,
                    Richiedente = organico.Persone["Anna Conti"].Utente,
                    Destinatario = team1.Capogruppo.Utente,
                    Decisore = team1.Capogruppo.Utente,
                    DecisaIl = accettataIl,
                    Stato = StatoRichiesta.Accettata,
                    AssegnazionePersona = new AssegnazionePersona
                    {
                        AssegnazioneTeam = assegnazioneAccettata,
                        AssegnatoIl = accettataIl,
                        Dipendente = organico.Persone["Davide Longo"],
                        Ruolo = Ruolo.Operaio
                    }
                },
                new()
                {
                    Dipendente = organico.Persone["Beatrice Villa"],
                    Barca = barca,
                    Data = oggi.AddDays(3),
                    Slot = Slot.Dalle12Alle18,
                    Ruolo = Ruolo.Muletista,
                    TeamRichiedente = team2,
                    Richiedente = organico.Persone["Anna Conti"].Utente,
                    Destinatario = team3.Capogruppo.Utente,
                    Decisore = team3.Capogruppo.Utente,
                    DecisaIl = RichiesteTempo.InizioSlot(oggi.AddDays(3), Slot.Dalle12Alle18).AddHours(-1),
                    Stato = StatoRichiesta.Rifiutata
                },
                new()
                {
                    Dipendente = organico.Persone["Luigi Marini"],
                    Barca = barca,
                    Data = dataScaduta,
                    Slot = Slot.Dalle0Alle6,
                    Ruolo = Ruolo.Muletista,
                    TeamRichiedente = team1,
                    Richiedente = team1.Capogruppo.Utente,
                    Destinatario = team3.Capogruppo.Utente,
                    Stato = StatoRichiesta.Scaduta
                },
                new()
                {
                    Dipendente = organico.Persone["Marta Pini"],
                    Barca = barca,
                    Data = oggi.AddDays(3),
                    Slot = Slot.Dalle6Alle12,
                    Ruolo = Ruolo.Operaio,
                    TeamRichiedente = team2,
                    Richiedente = organico.Persone["Anna Conti"].Utente,
                    Destinatario = organico.Supervisore,
                    Stato = StatoRichiesta.Ritirata
                },
                new()
                {
                    Dipendente = organico.Persone["Luigi Marini"],
                    Barca = barca,
                    Data = dataAnnullata,
                    Slot = Slot.Dalle12Alle18,
                    Ruolo = Ruolo.Muletista,
                    TeamRichiedente = team1,
                    Richiedente = team1.Capogruppo.Utente,
                    Destinatario = team3.Capogruppo.Utente,
                    Stato = StatoRichiesta.Annullata
                }
            };
        }
    }
}
