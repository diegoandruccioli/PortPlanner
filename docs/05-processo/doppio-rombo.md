# Il processo di progettazione: il Doppio Rombo

Questo documento racconta come è nato PortPlanner seguendo le quattro fasi del **Doppio Rombo** (scoperta, definizione, sviluppo, consegna). Serve a spiegare il perché delle scelte, con un rimando agli artefatti che le documentano. Risponde alla [#23](https://github.com/diegoandruccioli/PortPlanner/issues/23).

## Introduzione

Il Doppio Rombo è il processo indicato nelle slide del corso sull'elaborato (slide 13 di «9 - Proposte elaborati»): prima si **diverge** per mettere in discussione il problema e poi si **converge** su un enunciato; poi si ripete lo stesso movimento per le soluzioni.

PortPlanner è un'app per pianificare i turni di un porto con tre figure: il **supervisore** assegna i team alle barche, il **capogruppo** organizza il proprio team, il **dipendente** consulta quando lavora ([ruoli e regole di dominio](../02-progettazione/specifiche.md)). Il lavoro è stato diviso tra i tre componenti del gruppo tramite le [issue su GitHub](../../CONTRIBUTING.md), una per PR piccola.

## 1. Scoperta

**Cosa abbiamo fatto.** Siamo partiti da due fonti: il brief ricevuto dal docente, che ha fatto da cliente, e la ricerca su documenti. Il brief è raccolto nel documento di contesto iniziale ([citato in specifiche.md](../02-progettazione/specifiche.md)); lo sketch di partenza è in [sketch-progettazione-turni-porto.jpeg](../01-ricerca/sketch-progettazione-turni-porto.jpeg). Le regole sui turni sono state controllate su D.Lgs. 66/2003, CCNL dei porti e D.Lgs. 81/2015 ([regole-contrattuali-verificate.md](../01-ricerca/regole-contrattuali-verificate.md), 19/11/2026).

**Cosa abbiamo capito.**
- Il riposo di 11 ore vale per **tutti i turni**, non solo dopo il notturno ([regole verificate](../01-ricerca/regole-contrattuali-verificate.md)).
- Il materiale del cliente indicava 250 ore di straordinari per tutti; il CCNL dice 300 con orario a 36 ore e 250 con 38 ([regole verificate](../01-ricerca/regole-contrattuali-verificate.md)).
- «Un turno al giorno» e «preavviso 24 ore» per i chiamati sono regole del cliente, non di legge: le abbiamo accettate come regole di progetto ([regole verificate](../01-ricerca/regole-contrattuali-verificate.md)).

**Scelte e perché.** Le regole contrattuali producono **avvisi, mai blocchi**: i soli blocchi sono quelli già decisi col cliente (stessa persona su due siti nello slot, nave su più siti, partenza dopo l'arrivo della successiva) ([regole verificate](../01-ricerca/regole-contrattuali-verificate.md)).

## 2. Definizione

**Cosa abbiamo fatto.** Abbiamo trasformato il problema in [specifiche](../02-progettazione/specifiche.md) (panoramica, ruoli, flussi, glossario) e [specifiche dettagliate](../02-progettazione/specifiche-dettagliate.md) (regole di ogni pagina; in caso di contraddizione fanno fede queste).

**Cosa abbiamo capito.**
- **Il capogruppo è un incarico, non un ruolo**: può essere qualsiasi lavoratore a contratto, è fisso e non ha sostituto ([specifiche.md](../02-progettazione/specifiche.md), regole di dominio).
- L'assegnazione ha **due livelli**, la gestione della barca (3.0) e l'assegnazione puntuale di giorno e slot (2.0): **vince il livello più preciso** ([specifiche.md](../02-progettazione/specifiche.md)).
- Alcune regole non erano dette dal cliente, per esempio chi registra la malattia: abbiamo deciso che la registra il supervisore e l'abbiamo annotato come punto da confermare ([specifiche dettagliate](../02-progettazione/specifiche-dettagliate.md), sezione Assenze).

**Scelte e perché.**
- **Tre profili, non un'app unica.** Abbiamo valutato un'app unica per tutti e l'abbiamo scartata perché gli schermi sono diversi: supervisore e capogruppo usano desktop 1440×900, con griglie ampie, il dipendente il telefono 390×844 ([ruoli](../02-progettazione/specifiche.md)).
- **Poco bloccante, sempre con avvisi**: il supervisore può inserire un altro team anche in una barca gestita; il capogruppo viene avvisato ([specifiche.md](../02-progettazione/specifiche.md)).
- **Convenzioni di interazione comuni**: stato sempre con colore, icona e testo; un solo pulsante primario per schermata; toast con «Annulla» dopo ogni azione ([specifiche.md](../02-progettazione/specifiche.md), fondamenta).
- **Niente login con scelta del ruolo né versioni tablet disegnate**: decisi non necessari ([punti aperti](../02-progettazione/specifiche.md)).

## 3. Sviluppo

**Cosa abbiamo fatto.** Abbiamo disegnato le bozze SVG e il [prototipo cliccabile](../03-mockup/prototipo.html), poi analizzato il [modello dei dati](../04-architettura/modello-dati.md) sul [template del docente](../04-architettura/template-e-adattamento.md) e scritto il codice a PR piccole.

**Cosa abbiamo capito.**
- Il database in memoria **non fa rispettare indici e vincoli**: le regole (un solo team per slot, una persona su un solo sito per slot) vanno controllate nei servizi e provate con test, compreso un test sul seed ([modello dati](../04-architettura/modello-dati.md)).
- Le date del seed sono relative a oggi, così la demo è coerente in qualsiasi giorno (D3, [modello dati](../04-architettura/modello-dati.md)).

**Scelte e perché.**
- **Prototipo HTML al posto di Figma.** Il docente ha stabilito che prototipo e bozze SVG sostituiscono il file Figma ([README del mockup](../03-mockup/README.md)). Se prototipo e specifiche divergono, vale il prototipo per l'aspetto e le specifiche dettagliate per le regole.
- **Le decisioni sul modello sono numerate** (D1, D2, …) e ognuna ha il suo motivo nel [modello dati](../04-architettura/modello-dati.md). Alcuni esempi: il login passa da una tabella `Utente` separata (D1); il tempo di lavoro è continuo e gli slot contigui formano un blocco, così il riposo di 11 ore si misura tra blocchi (D19, D20); il capogruppo è sempre a contratto (D23); eliminare un team lo archivia senza perdere lo storico (D34).
- **Quattro blocchi voluti oltre ai tre ammessi** (V1, V2, V3, D2), decisi di proposito e non contrattuali ([punti aperti](../02-progettazione/specifiche.md), 7.2).

## 4. Consegna (da completare)

**Cosa abbiamo fatto finora.** Il codice è nel repository pubblico, con la CI che a ogni PR esegue build, test e prova di avvio ([CONTRIBUTING.md](../../CONTRIBUTING.md)). Come avviare l'app e quali pagine sono pronte è nel [README](../../README.md), sezioni «Avvio» e «Stato».

**Da completare a fine progetto:** stato finale delle pagine realizzate, esito delle verifiche finali e note per l'orale.

## Cosa è cambiato dopo i feedback

Il [giro del docente sul prototipo](test-usabilita/docente.md) (24/11/2026) ha dato esito positivo e nessuna modifica sostanziale. I feedback successivi hanno cambiato il modo di mostrare le informazioni, non il flusso:

- **Offcanvas** per Aggiungi, Richiedi dipendenti e Sostituisci nella 2.1 ([specifiche dettagliate](../02-progettazione/specifiche-dettagliate.md)).
- **Niente legende** nelle tabelle (28/11): le tabelle si descrivono da sole.
- **Linee della griglia sempre visibili**, anche tra celle colorate (29/11).
- **Home a 7 giorni, Pianificazione a 31**, con scorrimento verticale (01/12): le bozze con altri periodi sono state superate ([punti aperti](../02-progettazione/specifiche.md), 7.2).

Tutti i dettagli, con date e modifiche, sono in [test-usabilita/docente.md](test-usabilita/docente.md).

## Cosa faremmo diversamente

Dai limiti già documentati:

- **Più tester e utenti del dominio.** Un solo tester, il docente, che non è un utente finale: non sappiamo se un gruista o un capogruppo usa l'app senza spiegazioni ([limiti del test](test-usabilita/docente.md)). Faremmo un secondo giro con compiti scritti a priori e uguali per più persone.
- **Prototipo con dati coerenti.** Nel prototipo alcuni dati non sono coerenti tra una pagina e l'altra ([README del mockup](../03-mockup/README.md)); le pagine del capogruppo, aggiunte dopo, non hanno bozze proprie.
- **Verificare presto sul template.** L'avvio su un clone pulito e la rigenerazione dei bundle fuori da Visual Studio non erano verificati ([template e adattamento](../04-architettura/template-e-adattamento.md)).
