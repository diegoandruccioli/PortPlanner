# Test di usabilità sul prototipo: giro con il docente

Questo documento racconta il test di usabilità fatto sul prototipo cliccabile [prototipo.html](../../03-mockup/prototipo.html) prima di scrivere il codice, e i feedback successivi dello stesso docente. Risponde alla [#24](https://github.com/diegoandruccioli/PortPlanner/issues/24).

## Il giro del 24/11/2026

| | |
|---|---|
| **Chi** | Il docente del corso, in presenza di Diego Andruccioli. |
| **Quando** | Laboratorio del 24/11/2026, il giorno in cui è stato creato il repository. |
| **Cosa è stato provato** | Il prototipo cliccabile di allora ([vedi come si apre](../../03-mockup/README.md)), con il supervisore (desktop), il capogruppo (desktop) e il dipendente (mobile). |
| **Compito** | Navigazione libera e completa del prototipo per tutte e tre le figure, per provare l'esperienza d'uso reale. |
| **Esito** | Positivo. Nessuna modifica sostanziale chiesta. |

### Cosa è emerso

- **Offcanvas nelle schermate come la 2.1.** Il docente ha consigliato di usare un offcanvas per le azioni che aggiungono persone allo slot. È stato adottato: un solo offcanvas Bootstrap per «Aggiungi», «Richiedi dipendenti» e «Sostituisci» ([Offcanvas dipendenti](../../02-progettazione/specifiche-dettagliate.md), pagina 2.1).
- **Colori e simboli.** Qualche ritocco, senza cambiare la struttura delle schermate.

## Feedback successivi del docente

Dopo il primo giro il docente ha dato altre indicazioni, tutte recepite nelle specifiche e nel codice. Le date sono quelle in cui sono state registrate nel progetto.

| Data | Indicazione | Cosa abbiamo cambiato |
|---|---|---|
| 28/11/2026 | Le **legende delle tabelle non servono**: le tabelle si descrivono da sole. | Tolte le legende da Home, 3.0, Pianificazione, Assenze. Le icone senza testo hanno una nota accessibile ([Note sulle icone e legende](../../02-progettazione/specifiche-dettagliate.md)). |
| 29/11/2026 | Le **linee di separazione della griglia** devono vedersi sempre, anche tra celle colorate. | Il bordo viene dal grigio più scuro della scala Bootstrap, non dal grigio chiaro che spariva sulle celle azzurre. |
| 01/12/2026 | **Periodo e scorrimento delle griglie**: la Home mostra 7 giorni, la Pianificazione 31, con scorrimento verticale quando i siti non ci stanno. | Le bozze con altri periodi sono state superate; le specifiche e le pagine Home e Pianificazione seguono questa regola. |

## Cosa ne ricaviamo

- Il prototipo era comprensibile: il docente ha navigato tutte e tre le figure senza bloccarsi.
- Le richieste riguardano il modo di mostrare le informazioni (offcanvas, colori, simboli, linee, periodi), non il flusso o le regole del dominio.
- I feedback sono tutti già applicati o registrati nelle issue; non resta una lista di miglioramenti da fare per la [#50](https://github.com/diegoandruccioli/PortPlanner/issues/50).

## Limiti di questo test

- **Un solo tester**, e il docente non è un utente finale del dominio portuale. Il test non dice se un gruista o un capogruppo riesce a usare l'app senza spiegazioni.
- **Prototipo, non app:** i click portano alle schermate collegate, il trascinamento è simulato e alcuni dati non sono coerenti tra una pagina e l'altra ([README del mockup](../../03-mockup/README.md)).
- **Navigazione libera, senza compiti scritti a priori:** il docente ha provato l'esperienza d'uso sul prototipo, non ha svolto compiti misurabili uguali per più giri.
