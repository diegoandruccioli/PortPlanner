using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Services;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Infrastructure
{
    // Dati di partenza del dominio (utenti, lavoratori, team, siti, barche e turni).
    // Tutti i nomi sono inventati e tutte le date sono calcolate a partire da "oggi", così la demo
    // è coerente in qualsiasi giorno. Il contenuto riprende gli esempi del prototipo.
    public static class DataGenerator
    {
        // Stessa password per tutti gli utenti del seed. Vale solo per la demo.
        public const string PasswordDiProva = "Prova123";

        // Chi c'è nell'organico: il supervisore, i lavoratori e i team, per nome.
        private class Organico
        {
            public Utente Supervisore { get; set; }
            public Dictionary<string, Dipendente> Persone { get; } = new();
            public Dictionary<string, Team> Team { get; } = new();
        }

        // Riempie il database una sola volta. La data passata è il "oggi" della demo:
        // l'app usa quella di sistema, i test una data fissa.
        public static void Initialize(PortPlannerDbContext context, DateOnly oggi)
        {
            if (context.Utenti.Any())
            {
                return; // Il seed è già stato fatto.
            }

            var organico = CreaOrganico(oggi);
            var siti = CreaPianificazione(organico, oggi);

            context.Utenti.Add(organico.Supervisore);
            context.Team.AddRange(organico.Team.Values);
            context.Dipendenti.AddRange(organico.Persone.Values);
            context.Siti.AddRange(siti);
            var richieste = CreaRichieste(organico, siti, oggi);
            foreach (var richiesta in richieste)
            {
                richiesta.TeamRichiedenteIdStorico = richiesta.TeamRichiedente.Id;
                richiesta.TeamRichiedenteNomeStorico = richiesta.TeamRichiedente.Nome;
            }
            context.Richieste.AddRange(richieste);
            foreach (var richiesta in richieste.Where(r => r.AssegnazionePersona != null))
            {
                var assegnazione = richiesta.AssegnazionePersona;
                richiesta.ConservaAssegnazioneStorica(assegnazione.Id, assegnazione.DipendenteId);
            }
            context.Assenze.AddRange(CreaAssenze(organico, oggi));
            AggiungiAvvisiENotifiche(context, organico, oggi);
            AggiungiDisponibilitaEPreferenze(context, organico, siti, oggi);

            context.SaveChanges();
        }

        // Seed dell'anagrafica: supervisore, 25 lavoratori in 5 team più una persona senza team.
        private static Organico CreaOrganico(DateOnly oggi)
        {
            var organico = new Organico
            {
                Supervisore = NuovoUtente("Mario", "Rossi", supervisore: true),
            };

            // Team 1: capogruppo Luisa Bianchi.
            var luisa = Persona(organico, "Luisa", "Bianchi", Ruolo.Gruista, 36, oggi.AddYears(-8));
            Abilita(luisa, Ruolo.Muletista);
            AggiungiPatente(luisa, TipoPatente.Gru, oggi.AddDays(400));
            AggiungiPatente(luisa, TipoPatente.Muletto, oggi.AddDays(300));

            var elena = Persona(organico, "Elena", "Ricci", Ruolo.Muletista, 36, oggi.AddYears(-4));
            AggiungiPatente(elena, TipoPatente.Muletto, oggi.AddDays(250));

            // Carlo è abilitato come gruista ma non ha nessuna patente: serve per l'anomalia "senza patente valida".
            Persona(organico, "Carlo", "Fiore", Ruolo.Gruista, 36, oggi.AddYears(-1));
            Persona(organico, "Davide", "Longo", Ruolo.Operaio, 38, oggi.AddYears(-6));
            Persona(organico, "Irene", "Costa", Ruolo.Operaio, 36, oggi.AddYears(-2));
            NuovoTeam(organico, "Team 1", "Luisa Bianchi", "Elena Ricci", "Carlo Fiore", "Davide Longo", "Irene Costa");

            // Team 2: gestisce la Barca A. Capogruppo Anna Conti.
            var anna = Persona(organico, "Anna", "Conti", Ruolo.Gruista, 36, oggi.AddYears(-7));
            Abilita(anna, Ruolo.Muletista);
            AggiungiPatente(anna, TipoPatente.Gru, oggi.AddDays(500));
            AggiungiPatente(anna, TipoPatente.Muletto, oggi.AddDays(500));

            var luca = Persona(organico, "Luca", "Moro", Ruolo.Muletista, 36, oggi.AddYears(-5));
            AggiungiPatente(luca, TipoPatente.Muletto, oggi.AddDays(200));

            // Giorgio ha la patente del muletto scaduta: anomalia di anagrafica.
            var giorgio = Persona(organico, "Giorgio", "Neri", Ruolo.Muletista, 36, oggi.AddYears(-9));
            Abilita(giorgio, Ruolo.Gruista);
            AggiungiPatente(giorgio, TipoPatente.Gru, oggi.AddDays(180));
            AggiungiPatente(giorgio, TipoPatente.Muletto, oggi.AddDays(-15));

            Persona(organico, "Sara", "Fontana", Ruolo.Operaio, 36, oggi.AddYears(-3));
            Persona(organico, "Paolo", "Riva", Ruolo.Operaio, 38, oggi.AddYears(-3));
            NuovoTeam(organico, "Team 2", "Anna Conti", "Luca Moro", "Giorgio Neri", "Sara Fontana", "Paolo Riva");

            // Team 3: capogruppo Alessandro Gallo. Luigi Marini è a chiamata (senza monte ore).
            var alessandro = Persona(organico, "Alessandro", "Gallo", Ruolo.Gruista, 36, oggi.AddYears(-10));
            AggiungiPatente(alessandro, TipoPatente.Gru, oggi.AddDays(350));

            var luigi = Persona(organico, "Luigi", "Marini", Ruolo.Muletista, null, oggi.AddYears(-2), TipoContratto.AChiamata);
            luigi.TipoContrattoPrecedente = TipoContratto.AContratto;
            luigi.OreSettimanaliPrecedenti = 36;
            luigi.DataCambioContratto = oggi.AddDays(-60);
            AggiungiPatente(luigi, TipoPatente.Muletto, oggi.AddDays(45));

            var beatrice = Persona(organico, "Beatrice", "Villa", Ruolo.Muletista, 36, oggi.AddYears(-4));
            AggiungiPatente(beatrice, TipoPatente.Muletto, oggi.AddDays(420));

            Persona(organico, "Nicola", "Greco", Ruolo.Operaio, 38, oggi.AddYears(-5));
            Persona(organico, "Chiara", "Serra", Ruolo.Operaio, 36, oggi.AddYears(-1));
            NuovoTeam(organico, "Team 3", "Alessandro Gallo", "Luigi Marini", "Beatrice Villa", "Nicola Greco", "Chiara Serra");

            // Team 4: capogruppo Stefano Fabbri. Valentina Testa ha la patente della gru in scadenza.
            var stefano = Persona(organico, "Stefano", "Fabbri", Ruolo.Gruista, 36, oggi.AddYears(-11));
            Abilita(stefano, Ruolo.Muletista);
            AggiungiPatente(stefano, TipoPatente.Gru, oggi.AddDays(600));
            AggiungiPatente(stefano, TipoPatente.Muletto, oggi.AddDays(600));

            var marco = Persona(organico, "Marco", "Bruno", Ruolo.Muletista, 36, oggi.AddYears(-4));
            AggiungiPatente(marco, TipoPatente.Muletto, oggi.AddDays(280));

            var valentina = Persona(organico, "Valentina", "Testa", Ruolo.Gruista, 36, oggi.AddYears(-6));
            AggiungiPatente(valentina, TipoPatente.Gru, oggi.AddDays(12));

            Persona(organico, "Matteo", "Sala", Ruolo.Operaio, 36, oggi.AddYears(-2));
            Persona(organico, "Federica", "Gori", Ruolo.Operaio, 38, oggi.AddYears(-3));
            NuovoTeam(organico, "Team 4", "Stefano Fabbri", "Marco Bruno", "Valentina Testa", "Matteo Sala", "Federica Gori");

            // Team 5: capogruppo Roberto Vitale. Andrea ha il contratto scaduto, Laura inizia tra dieci giorni.
            var roberto = Persona(organico, "Roberto", "Vitale", Ruolo.Gruista, 36, oggi.AddYears(-12));
            AggiungiPatente(roberto, TipoPatente.Gru, oggi.AddDays(450));

            var silvia = Persona(organico, "Silvia", "Monti", Ruolo.Muletista, 36, oggi.AddYears(-3));
            AggiungiPatente(silvia, TipoPatente.Muletto, oggi.AddDays(330));

            Persona(organico, "Andrea", "Pellegrini", Ruolo.Operaio, 36, oggi.AddYears(-3), fine: oggi.AddDays(-5));
            Persona(organico, "Laura", "Basile", Ruolo.Operaio, 36, oggi.AddDays(10));
            NuovoTeam(organico, "Team 5", "Roberto Vitale", "Silvia Monti", "Andrea Pellegrini", "Laura Basile");

            // Straordinari già fatti quest'anno, prima dei turni della demo (valori del prototipo).
            foreach (var (nome, ore) in new[]
                     {
                         ("Giorgio Neri", 52), ("Marco Bruno", 74), ("Anna Conti", 118),
                         ("Carlo Fiore", 96), ("Sara Fontana", 60), ("Luca Moro", 88)
                     })
            {
                organico.Persone[nome].StraordinariPregressi = ore;
                organico.Persone[nome].AnnoStraordinariPregressi = oggi.Year;
            }

            // Marta non è in nessun team.
            Persona(organico, "Marta", "Pini", Ruolo.Operaio, 36, oggi.AddDays(-90));

            return organico;
        }

        private static Utente NuovoUtente(string nome, string cognome, bool supervisore = false) => new()
        {
            Email = $"{nome}.{cognome}@portplanner.it".ToLowerInvariant(),
            PasswordHash = Utente.CalcolaHash(PasswordDiProva),
            Nome = nome,
            Cognome = cognome,
            IsSupervisore = supervisore,
        };

        // Crea un lavoratore con il suo utente e lo aggiunge all'organico, con il nome completo come chiave.
        // Le ore settimanali sono vuote per chi è a chiamata.
        private static Dipendente Persona(Organico organico, string nome, string cognome, Ruolo principale, int? ore,
            DateOnly inizioContratto, TipoContratto contratto = TipoContratto.AContratto, DateOnly? fine = null)
        {
            var dipendente = new Dipendente
            {
                Utente = NuovoUtente(nome, cognome),
                // Numeri chiaramente finti, il repository è pubblico.
                Telefono = $"+39 000 000 {organico.Persone.Count + 101:0000}",
                TipoContratto = contratto,
                OreSettimanali = ore,
                DataInizioContratto = inizioContratto,
                DataFineContratto = fine,
                RuoloPrincipale = principale,
            };

            organico.Persone.Add($"{nome} {cognome}", dipendente);
            return dipendente;
        }

        // Un ruolo in più oltre a quello principale. L'Operaio non si aggiunge mai: lo può fare chiunque.
        private static void Abilita(Dipendente dipendente, Ruolo ruolo)
        {
            dipendente.Ruoli.Add(new DipendenteRuolo { Ruolo = ruolo });
        }

        private static void AggiungiPatente(Dipendente dipendente, TipoPatente tipo, DateOnly scadenza)
        {
            dipendente.Patenti.Add(new Patente { Tipo = tipo, Scadenza = scadenza });
        }

        // Il primo nome è il capogruppo; l'elenco comprende anche lui, perché è un membro del team.
        private static void NuovoTeam(Organico organico, string nome, params string[] membri)
        {
            var team = new Team { Nome = nome, Capogruppo = organico.Persone[membri[0]] };

            foreach (var membro in membri)
                team.Membri.Add(organico.Persone[membro]);

            organico.Team.Add(nome, team);
        }

        // Seed della pianificazione: 4 siti, 7 barche e i turni dei team.
        // I giorni sono scritti come distanza da oggi (0 = oggi, 3 = tra tre giorni).
        // Non c'è storico: tutto parte da oggi in avanti.
        private static List<Sito> CreaPianificazione(Organico organico, DateOnly oggi)
        {
            var siti = new List<Sito>();
            for (var i = 1; i <= 4; i++)
                siti.Add(new Sito { Nome = $"Sito {i}", Ordine = i });

            // I turni li compongo con i nomi, così si leggono come nel prototipo.
            Dipendente P(string nomeCompleto) => organico.Persone[nomeCompleto];
            Team T(string nome) => organico.Team[nome];

            // Barca A: sito 1, oggi + 3 giorni. La gestisce il Team 2, quindi il suo capogruppo sceglie
            // gli slot lavorabili; il supervisore ha inserito altri team e bloccato alcuni slot.
            var barcaA = NuovaBarca("Barca A", oggi, 0, 3, TipoMerce.Container, 1200, T("Team 2"));
            Blocca(barcaA, oggi, (0, Slot.Dalle18Alle24), (1, Slot.Dalle0Alle6), (1, Slot.Dalle18Alle24), (2, Slot.Dalle6Alle12), (3, Slot.Dalle0Alle6));
            // Carlo Fiore fa il gruista senza avere la patente: anomalia di assegnazione.
            Assegna(barcaA, oggi, 0, Slot.Dalle0Alle6, T("Team 1"), OrigineAssegnazione.Supervisore,
                (P("Carlo Fiore"), Ruolo.Gruista), (P("Elena Ricci"), Ruolo.Muletista), (P("Davide Longo"), Ruolo.Operaio), (P("Irene Costa"), Ruolo.Operaio));
            // Giorgio Neri fa il muletista con la patente scaduta.
            Assegna(barcaA, oggi, 0, Slot.Dalle6Alle12, T("Team 2"), OrigineAssegnazione.Capogruppo,
                (P("Anna Conti"), Ruolo.Gruista), (P("Giorgio Neri"), Ruolo.Muletista), (P("Sara Fontana"), Ruolo.Operaio));
            Assegna(barcaA, oggi, 1, Slot.Dalle6Alle12, T("Team 1"), OrigineAssegnazione.Supervisore,
                (P("Luisa Bianchi"), Ruolo.Gruista), (P("Elena Ricci"), Ruolo.Muletista), (P("Davide Longo"), Ruolo.Operaio));
            Assegna(barcaA, oggi, 1, Slot.Dalle12Alle18, T("Team 3"), OrigineAssegnazione.Supervisore,
                (P("Alessandro Gallo"), Ruolo.Gruista), (P("Luigi Marini"), Ruolo.Muletista), (P("Nicola Greco"), Ruolo.Operaio));
            // L'assenza di Anna Conti copre oggi + 2 ... oggi + 4; il Team 2 lavora senza di lei.
            Assegna(barcaA, oggi, 2, Slot.Dalle12Alle18, T("Team 2"), OrigineAssegnazione.Supervisore,
                (P("Giorgio Neri"), Ruolo.Gruista), (P("Luca Moro"), Ruolo.Muletista), (P("Paolo Riva"), Ruolo.Operaio));
            // Venerdì Giorgio Neri lavora 12 ore di fila (6-12 e 12-18).
            Assegna(barcaA, oggi, 3, Slot.Dalle6Alle12, T("Team 2"), OrigineAssegnazione.Capogruppo,
                (P("Giorgio Neri"), Ruolo.Gruista), (P("Luca Moro"), Ruolo.Muletista), (P("Sara Fontana"), Ruolo.Operaio));
            Assegna(barcaA, oggi, 3, Slot.Dalle12Alle18, T("Team 2"), OrigineAssegnazione.Capogruppo,
                (P("Giorgio Neri"), Ruolo.Gruista), (P("Luca Moro"), Ruolo.Muletista), (P("Paolo Riva"), Ruolo.Operaio));

            // Barca B: sito 2, oggi + 4 giorni. La gestisce il Team 4.
            var barcaB = NuovaBarca("Barca B", oggi, 0, 4, TipoMerce.RinfuseSolide, 5000, T("Team 4"));
            Blocca(barcaB, oggi, (0, Slot.Dalle0Alle6), (3, Slot.Dalle18Alle24));
            Assegna(barcaB, oggi, 0, Slot.Dalle6Alle12, T("Team 4"), OrigineAssegnazione.Capogruppo,
                (P("Stefano Fabbri"), Ruolo.Gruista), (P("Marco Bruno"), Ruolo.Muletista), (P("Matteo Sala"), Ruolo.Operaio), (P("Federica Gori"), Ruolo.Operaio));
            Assegna(barcaB, oggi, 0, Slot.Dalle12Alle18, T("Team 4"), OrigineAssegnazione.Capogruppo,
                (P("Valentina Testa"), Ruolo.Gruista), (P("Marco Bruno"), Ruolo.Muletista), (P("Matteo Sala"), Ruolo.Operaio), (P("Federica Gori"), Ruolo.Operaio));
            // Marta Pini non ha un team: il supervisore la aggiunge direttamente.
            Assegna(barcaB, oggi, 1, Slot.Dalle0Alle6, T("Team 5"), OrigineAssegnazione.Supervisore,
                (P("Roberto Vitale"), Ruolo.Gruista), (P("Silvia Monti"), Ruolo.Muletista), (P("Marta Pini"), Ruolo.Operaio));
            // Marco Bruno finisce alle 24 e riparte alle 0: sono 12 ore di lavoro di fila a cavallo di mezzanotte.
            Assegna(barcaB, oggi, 1, Slot.Dalle18Alle24, T("Team 4"), OrigineAssegnazione.Capogruppo,
                (P("Stefano Fabbri"), Ruolo.Gruista), (P("Marco Bruno"), Ruolo.Muletista), (P("Federica Gori"), Ruolo.Operaio));
            Assegna(barcaB, oggi, 2, Slot.Dalle0Alle6, T("Team 4"), OrigineAssegnazione.Capogruppo,
                (P("Valentina Testa"), Ruolo.Gruista), (P("Marco Bruno"), Ruolo.Muletista), (P("Matteo Sala"), Ruolo.Operaio));
            // Luigi Marini (a chiamata) lavora venerdì alle 12-18 su questa barca.
            Assegna(barcaB, oggi, 3, Slot.Dalle12Alle18, T("Team 3"), OrigineAssegnazione.Supervisore,
                (P("Alessandro Gallo"), Ruolo.Gruista), (P("Luigi Marini"), Ruolo.Muletista), (P("Chiara Serra"), Ruolo.Operaio));
            Assegna(barcaB, oggi, 4, Slot.Dalle6Alle12, T("Team 4"), OrigineAssegnazione.Capogruppo,
                (P("Stefano Fabbri"), Ruolo.Gruista), (P("Marco Bruno"), Ruolo.Muletista), (P("Matteo Sala"), Ruolo.Operaio), (P("Federica Gori"), Ruolo.Operaio));

            // Barca C: sito 4, da oggi + 3 a oggi + 6. Nessun team la gestisce.
            var barcaC = NuovaBarca("Barca C", oggi, 3, 6, TipoMerce.MerciVarie, 800, null);
            Blocca(barcaC, oggi, (3, Slot.Dalle0Alle6));
            Assegna(barcaC, oggi, 3, Slot.Dalle18Alle24, T("Team 5"), OrigineAssegnazione.Supervisore,
                (P("Roberto Vitale"), Ruolo.Gruista), (P("Silvia Monti"), Ruolo.Muletista));
            Assegna(barcaC, oggi, 4, Slot.Dalle6Alle12, T("Team 1"), OrigineAssegnazione.Supervisore,
                (P("Luisa Bianchi"), Ruolo.Gruista), (P("Elena Ricci"), Ruolo.Muletista), (P("Irene Costa"), Ruolo.Operaio));
            // Luca Moro è del Team 2 ma il supervisore lo aggiunge al Team 5 per questo slot.
            // Andrea Pellegrini ha il contratto scaduto: anomalia di anagrafica.
            Assegna(barcaC, oggi, 5, Slot.Dalle12Alle18, T("Team 5"), OrigineAssegnazione.Supervisore,
                (P("Roberto Vitale"), Ruolo.Gruista), (P("Luca Moro"), Ruolo.Muletista), (P("Andrea Pellegrini"), Ruolo.Operaio));
            Assegna(barcaC, oggi, 6, Slot.Dalle12Alle18, T("Team 3"), OrigineAssegnazione.Supervisore,
                (P("Alessandro Gallo"), Ruolo.Gruista), (P("Luigi Marini"), Ruolo.Muletista), (P("Chiara Serra"), Ruolo.Operaio));

            // Barca D: sito 2, dopo una settimana (la Barca B è già partita). Nessun gestore.
            var barcaD = NuovaBarca("Barca D", oggi, 7, 10, TipoMerce.ProdottiForestali, 2500, null);
            Assegna(barcaD, oggi, 7, Slot.Dalle6Alle12, T("Team 2"), OrigineAssegnazione.Supervisore,
                (P("Anna Conti"), Ruolo.Gruista), (P("Luca Moro"), Ruolo.Muletista), (P("Giorgio Neri"), Ruolo.Operaio), (P("Sara Fontana"), Ruolo.Operaio));
            Assegna(barcaD, oggi, 8, Slot.Dalle12Alle18, T("Team 2"), OrigineAssegnazione.Supervisore,
                (P("Anna Conti"), Ruolo.Gruista), (P("Luca Moro"), Ruolo.Muletista), (P("Giorgio Neri"), Ruolo.Operaio), (P("Paolo Riva"), Ruolo.Operaio));
            Assegna(barcaD, oggi, 9, Slot.Dalle0Alle6, T("Team 4"), OrigineAssegnazione.Supervisore,
                (P("Stefano Fabbri"), Ruolo.Gruista), (P("Marco Bruno"), Ruolo.Muletista), (P("Federica Gori"), Ruolo.Operaio));

            // Barca E: sito 3, dopo una settimana. La gestisce il Team 1.
            var barcaE = NuovaBarca("Barca E", oggi, 7, 11, TipoMerce.Rotabili, 600, T("Team 1"));
            Blocca(barcaE, oggi, (7, Slot.Dalle0Alle6), (10, Slot.Dalle18Alle24));
            Assegna(barcaE, oggi, 7, Slot.Dalle12Alle18, T("Team 4"), OrigineAssegnazione.Supervisore,
                (P("Valentina Testa"), Ruolo.Gruista), (P("Marco Bruno"), Ruolo.Muletista), (P("Matteo Sala"), Ruolo.Operaio));
            Assegna(barcaE, oggi, 8, Slot.Dalle6Alle12, T("Team 1"), OrigineAssegnazione.Capogruppo,
                (P("Luisa Bianchi"), Ruolo.Gruista), (P("Elena Ricci"), Ruolo.Muletista), (P("Davide Longo"), Ruolo.Operaio));
            Assegna(barcaE, oggi, 9, Slot.Dalle18Alle24, T("Team 1"), OrigineAssegnazione.Capogruppo,
                (P("Carlo Fiore"), Ruolo.Gruista), (P("Elena Ricci"), Ruolo.Muletista), (P("Irene Costa"), Ruolo.Operaio));

            // Barca F e Barca G arrivano dopo la seconda settimana: riempiono la vista a 31 giorni.
            // I loro turni non hanno anomalie, così i casi di esempio restano quelli delle barche precedenti.
            var barcaF = NuovaBarca("Barca F", oggi, 13, 18, TipoMerce.Container, 900, T("Team 3"));
            Blocca(barcaF, oggi, (13, Slot.Dalle18Alle24), (18, Slot.Dalle0Alle6));
            Assegna(barcaF, oggi, 13, Slot.Dalle6Alle12, T("Team 3"), OrigineAssegnazione.Capogruppo,
                (P("Alessandro Gallo"), Ruolo.Gruista), (P("Beatrice Villa"), Ruolo.Muletista), (P("Nicola Greco"), Ruolo.Operaio));
            Assegna(barcaF, oggi, 14, Slot.Dalle12Alle18, T("Team 3"), OrigineAssegnazione.Capogruppo,
                (P("Alessandro Gallo"), Ruolo.Gruista), (P("Beatrice Villa"), Ruolo.Muletista), (P("Chiara Serra"), Ruolo.Operaio));
            Assegna(barcaF, oggi, 15, Slot.Dalle6Alle12, T("Team 1"), OrigineAssegnazione.Supervisore,
                (P("Luisa Bianchi"), Ruolo.Gruista), (P("Elena Ricci"), Ruolo.Muletista), (P("Davide Longo"), Ruolo.Operaio));
            Assegna(barcaF, oggi, 17, Slot.Dalle6Alle12, T("Team 3"), OrigineAssegnazione.Capogruppo,
                (P("Alessandro Gallo"), Ruolo.Gruista), (P("Beatrice Villa"), Ruolo.Muletista), (P("Nicola Greco"), Ruolo.Operaio));

            var barcaG = NuovaBarca("Barca G", oggi, 15, 21, TipoMerce.RinfuseLiquide, 3000, null);
            Assegna(barcaG, oggi, 15, Slot.Dalle6Alle12, T("Team 4"), OrigineAssegnazione.Supervisore,
                (P("Stefano Fabbri"), Ruolo.Gruista), (P("Matteo Sala"), Ruolo.Operaio), (P("Federica Gori"), Ruolo.Operaio));
            Assegna(barcaG, oggi, 15, Slot.Dalle12Alle18, T("Team 3"), OrigineAssegnazione.Supervisore,
                (P("Alessandro Gallo"), Ruolo.Gruista), (P("Beatrice Villa"), Ruolo.Muletista), (P("Chiara Serra"), Ruolo.Operaio));
            Assegna(barcaG, oggi, 16, Slot.Dalle12Alle18, T("Team 4"), OrigineAssegnazione.Supervisore,
                (P("Stefano Fabbri"), Ruolo.Gruista), (P("Matteo Sala"), Ruolo.Operaio));
            Assegna(barcaG, oggi, 19, Slot.Dalle6Alle12, T("Team 1"), OrigineAssegnazione.Supervisore,
                (P("Luisa Bianchi"), Ruolo.Gruista), (P("Elena Ricci"), Ruolo.Muletista), (P("Irene Costa"), Ruolo.Operaio));
            Assegna(barcaG, oggi, 20, Slot.Dalle12Alle18, T("Team 5"), OrigineAssegnazione.Supervisore,
                (P("Roberto Vitale"), Ruolo.Gruista), (P("Silvia Monti"), Ruolo.Muletista));

            siti[0].Barche.Add(barcaA);
            siti[1].Barche.Add(barcaB);
            siti[3].Barche.Add(barcaC);
            siti[1].Barche.Add(barcaD);
            siti[2].Barche.Add(barcaE);
            siti[0].Barche.Add(barcaF);
            siti[3].Barche.Add(barcaG);

            return siti;
        }

        // Il sito si collega dopo, aggiungendo la barca alle sue Barche.
        // Con un team gestore la barca ha la sua gestione; senza, la gestione c'è ma è vuota.
        private static Barca NuovaBarca(string nome, DateOnly oggi, int giornoArrivo, int giornoPartenza,
            TipoMerce merce, int tonnellate, Team gestore) => new()
        {
            Nome = nome,
            Arrivo = oggi.AddDays(giornoArrivo),
            Partenza = oggi.AddDays(giornoPartenza),
            TipoMerce = merce,
            QuantitaMerce = tonnellate,
            Gestione = new GestioneBarca { TeamGestore = gestore },
        };

        private static void Blocca(Barca barca, DateOnly oggi, params (int Giorno, Slot Slot)[] slot)
        {
            foreach (var (giorno, s) in slot)
                barca.SlotNonLavorativi.Add(new SlotNonLavorativo { Data = oggi.AddDays(giorno), Slot = s });
        }

        private static void Assegna(Barca barca, DateOnly oggi, int giorno, Slot slot, Team team,
            OrigineAssegnazione origine, params (Dipendente Persona, Ruolo Ruolo)[] persone)
        {
            var assegnazione = new AssegnazioneTeam
            {
                Data = oggi.AddDays(giorno),
                Slot = slot,
                Team = team,
                Origine = origine,
            };

            // Nella demo anche i turni già presenti hanno uno storico, compresi quelli del capogruppo.
            var assegnatoIl = giorno == 0
                ? RichiesteTempo.InizioSlot(oggi, slot).AddHours(-12)
                : IstanteSeed(oggi, -1);
            foreach (var (persona, ruolo) in persone)
                assegnazione.Persone.Add(new AssegnazionePersona { Dipendente = persona, Ruolo = ruolo, AssegnatoIl = assegnatoIl });

            barca.AssegnazioniTeam.Add(assegnazione);
        }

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

        // Il seed include ferie, permesso, malattia e assenze con esiti diversi per la demo.
        private static List<Assenza> CreaAssenze(Organico organico, DateOnly oggi)
        {
            // I giorni dell'assenza di Anna sono offset da oggi, inclusi, non giorni fissi della settimana.
            var istanteDecisione = new DateTimeOffset(oggi.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

            return new List<Assenza>
            {
                new()
                {
                    Dipendente = organico.Persone["Anna Conti"],
                    Tipo = TipoAssenza.Ferie,
                    Dal = oggi.AddDays(2),
                    Al = oggi.AddDays(4),
                    Motivo = "Ferie programmate",
                    Stato = StatoAssenza.Approvata,
                    Decisore = organico.Supervisore,
                    DecisaIl = istanteDecisione
                },
                new()
                {
                    Dipendente = organico.Persone["Sara Fontana"],
                    Tipo = TipoAssenza.Permesso,
                    Dal = oggi.AddDays(6),
                    Al = oggi.AddDays(6),
                    Motivo = "Impegno personale",
                    Stato = StatoAssenza.InAttesa
                },
                new()
                {
                    Dipendente = organico.Persone["Marco Bruno"],
                    Tipo = TipoAssenza.Malattia,
                    Dal = oggi.AddDays(8),
                    Al = oggi.AddDays(9),
                    Motivo = "Malattia",
                    Stato = StatoAssenza.Approvata,
                    Decisore = organico.Supervisore,
                    DecisaIl = istanteDecisione
                },
                new()
                {
                    Dipendente = organico.Persone["Giorgio Neri"],
                    Tipo = TipoAssenza.Ferie,
                    Dal = oggi.AddDays(10),
                    Al = oggi.AddDays(10),
                    Stato = StatoAssenza.Rifiutata,
                    MotivoRifiuto = "Periodo non disponibile",
                    Decisore = organico.Supervisore,
                    DecisaIl = istanteDecisione
                }
            };
        }

        // Seed di esempio per avvisi e notifiche, con date relative alla data di avvio.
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
            var culturaItaliana = CultureInfo.GetCultureInfo("it-IT");
            var giorno = turno.Data.ToString("ddd d MMM", culturaItaliana);
            giorno = char.ToUpper(giorno[0], culturaItaliana) + giorno[1..];
            context.Notifiche.AddRange(
                new Notifica
                {
                    Id = Guid.NewGuid(),
                    DipendenteId = persona.DipendenteId,
                    Tipo = TipoNotifica.NuovoTurno,
                    Titolo = "Nuovo turno assegnato",
                    Dettaglio = $"{giorno} · {turno.Slot.OraInizio()} – {turno.Slot.OraFine()} · {turno.Barca.Nome} · {turno.Barca.Sito.Nome} · è stato assegnato",
                    Link = "/Dipendente/Turni",
                    Letto = false,
                    Data = persona.AssegnatoIl.Value,
                    BarcaTurnoId = turno.BarcaId,
                    GiornoTurno = turno.Data,
                    SlotTurno = turno.Slot
                },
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
