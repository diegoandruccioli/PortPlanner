# PortPlanner

Pianificazione turni di un porto — progetto d'esame del Laboratorio di Interfaccia Uomo-Macchina (UniBo Cesena, AA 2026-2027).

Gruppo: Diego Andruccioli, Rei Mici, Giovanni Morelli.

## Origine del codice

Partito dal template del docente [onitsmart/Unibo-Template](https://github.com/onitsmart/Unibo-Template) (commit `c626ada`), con namespace rinominati `Template` → `PortPlanner`. Stack: ASP.NET Core MVC (net8.0), Entity Framework Core (InMemory), Vue 2 + TypeScript, SignalR, Bootstrap 5, SG4MVC.

## Struttura

- `src/PortPlanner` — Core: entità, DbContext, servizi (Query/Command), seed
- `src/PortPlanner.Web` — Web: controller, ViewModel, view Razor, SignalR, script TS/Vue, CSS

## Avvio

```bash
cd src/PortPlanner.Web
npm install
dotnet run
```

`npm install` è obbligatorio: `Startup.cs` serve `node_modules/` come file provider e senza la cartella l'app non parte.

App su `http://localhost:5178`. La password di prova è la stessa per tutti gli utenti: `Prova123` (solo demo, dati inventati).

| Profilo | Email | Cosa si vede |
|---|---|---|
| Supervisore | `mario.rossi@portplanner.it` | non è un lavoratore, nessun team |
| Capogruppo | `anna.conti@portplanner.it` | capogruppo del Team 2 |
| Dipendente | `sara.fontana@portplanner.it` | lavoratrice del Team 2 |
| Dipendente senza team | `marta.pini@portplanner.it` | nessun team |
| Dipendente a chiamata | `luigi.marini@portplanner.it` | Team 3, contratto a chiamata |

Gli altri utenti seguono lo stesso schema, `nome.cognome@portplanner.it`.

## Stato

Progetto in corso. Le schermate seguono il prototipo in `docs/03-mockup/`; le regole di ogni pagina sono in [specifiche-dettagliate.md](docs/02-progettazione/specifiche-dettagliate.md).

| Profilo | Pagine realizzate | Pagine ancora da realizzare |
|---|---|---|
| Supervisore | Home, Pianificazione, dettaglio del giorno, gestione dello slot, Team, Utenti, Ore | gestione della barca, Live sito, Richieste, Assenze |
| Capogruppo | Home | tutte le altre voci del menu e le pagine aperte dalla Home |
| Dipendente | Turni, Disponibilità (a chiamata), Profilo e preferenze | notifiche, assenze, pagina «Le mie ore» |

Sono pronti anche i servizi di Richieste, Assenze, Avvisi, Notifiche e Disponibilità. Le Home del supervisore e del capogruppo, il badge Avvisi e la campanella del dipendente si aggiornano con SignalR: funzionamento e limiti sono nella [documentazione degli eventi in tempo reale](docs/04-architettura/template-e-adattamento.md#eventi-in-tempo-reale). Le pagine mancanti sono nelle [issue aperte](https://github.com/diegoandruccioli/PortPlanner/issues).

## Documentazione

- [Ricerca](docs/01-ricerca/): sketch iniziale e regole contrattuali verificate
- [Progettazione](docs/02-progettazione/): [specifiche](docs/02-progettazione/specifiche.md) e [specifiche dettagliate](docs/02-progettazione/specifiche-dettagliate.md) (fanno fede in caso di contraddizione)
- [Mockup](docs/03-mockup/README.md): prototipo cliccabile e bozze
- [Architettura](docs/04-architettura/template-e-adattamento.md): template e piano di adattamento
- [Test di usabilità con il docente](docs/05-processo/test-usabilita/docente.md)
- [Il processo di progettazione: il Doppio Rombo](docs/05-processo/doppio-rombo.md)
