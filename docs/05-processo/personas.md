# Personas di PortPlanner

Le quattro personas rappresentano tre profili applicativi. Sara e Luigi condividono il profilo Dipendente e hanno percorsi diversi perché il contratto incide su disponibilità e riepilogo delle ore.

## Metodo e fonti

Le personas sono archetipi fittizi. Il profilo, il contratto, il team e le mansioni riprendono i dati dimostrativi del progetto. I contesti d’uso, gli obiettivi, i bisogni, le frustrazioni e gli scenari sono ipotesi progettuali che illustrano perché le schermate sono state organizzate così. [Dati dimostrativi](../../src/PortPlanner/Infrastructure/DataGenerator.cs) · [Ruoli e dati del prototipo](../02-progettazione/specifiche.md#ruoli)

Il punto di partenza è il brief del docente nel ruolo di cliente, rielaborato con lo sketch, la ricerca documentale, le specifiche e il prototipo. Le tabelle descrivono le risposte previste dal progetto. Per le regole fanno fede le specifiche dettagliate e le bozze illustrano la soluzione visiva. [Sketch iniziale](../01-ricerca/sketch-progettazione-turni-porto.jpeg) · [Ricerca sulle regole](../01-ricerca/regole-contrattuali-verificate.md) · [Specifiche dettagliate](../02-progettazione/specifiche-dettagliate.md) · [Mockup](../03-mockup/README.md) · [Doppio Rombo](./doppio-rombo.md)

Il docente ha esplorato liberamente il prototipo e ha dato riscontri sulle schermate. Il test documenta quel confronto con il cliente didattico. La verifica delle personas con lavoratori portuali reali resta aperta. [Test di usabilità con il docente](./test-usabilita/docente.md)

## Mario Rossi — Supervisore

- **Profilo e contesto professionale.** Supervisiona la pianificazione dei siti, delle barche e dei turni. Nel seed il suo profilo è separato dall’organico dei lavoratori dei team.
- **Contesto d’uso e dispositivo.** Usa il desktop (riferimento 1440 × 900) per confrontare più siti durante la pianificazione e per intervenire quando cambia la copertura di uno slot.
- **Obiettivi.** Distribuire i team tra le barche, mantenere coperti gli slot e gestire richieste e assenze con una visione d’insieme.
- **Bisogni.** Passare dalla situazione attuale a quella dei prossimi giorni. Prima di assegnare una persona, consultare competenze, patenti, ore e anomalie pertinenti.
- **Frustrazioni ipotizzate.** Dover cercare su più schermate quale turno è rimasto scoperto e ricostruire il motivo di un avviso mentre decide chi assegnare.
- **Scenario ipotetico.** Mario apre una richiesta di permesso che interessa uno slot già assegnato. Controlla i turni coinvolti, approva il permesso e torna al dettaglio dello slot per coprirlo. Valuta l’anomalia segnalata prima di intervenire sulle assegnazioni.

| Bisogno concreto | Risposta di PortPlanner | Riferimento |
| --- | --- | --- |
| Capire dove serve intervenire e con quale priorità | La Home mostra la Vista Live e i prossimi sette giorni. Il Live sito dettaglia lo slot corrente in sola lettura. La Pianificazione a 31 giorni permette di individuare anomalie e arrivare al giorno interessato. | [Live sito](../03-mockup/svg/04-maschera-1-live-sito-con-team-1440x900.svg) · [Pianificazione](../02-progettazione/specifiche-dettagliate.md#pagina-5--pianificazione-tutti-i-siti-supervisore) |
| Affidare una barca e coprire uno slot preciso | La gestione della barca identifica il team gestore. Dal dettaglio del giorno Mario può imporre un’assegnazione puntuale, che prevale sulla gestione generale. La pagina Team aiuta a verificare la composizione prima della scelta. | [Storyboard dell’assegnazione](./storyboard.md#1-il-supervisore-assegna-un-team-a-una-barca) · [Gestione team](../03-mockup/svg/23-gestione-team-1440x900.svg) |
| Valutare chi può coprire un turno | Utenti, Dettaglio utente e Ore distinguono competenze, patenti, ore e anomalie. I vincoli contrattuali producono avvisi per la decisione. Una doppia assegnazione della stessa persona su due siti nello stesso slot è un blocco. | [Filtri e avvisi](../02-progettazione/specifiche-dettagliate.md#filtri-avvisi-in-gestione-utenti-e-pianificazione) · [Ore](../03-mockup/svg/103-ore-e-straordinari-supervisore-1440x900.svg) |
| Decidere senza perdere di vista gli effetti sui turni | Assenze mostra i turni che diventano scoperti dopo l’approvazione. Richieste raccoglie gli stati e consente a Mario di decidere per conto del capogruppo quando serve. | [Assenze](../02-progettazione/specifiche-dettagliate.md#assenze-ferie-permessi-malattia) · [Service blueprint](./service-blueprint.md) |

## Anna Conti — Capogruppo del Team 2

- **Profilo e contesto professionale.** Gruista a contratto del Team 2. Il coordinamento del team è un incarico che si aggiunge alla sua mansione e permane anche durante un’assenza.
- **Contesto d’uso e dispositivo.** Usa il desktop (riferimento 1440 × 900) per confrontare gli slot della barca affidata con i turni del team e consultare le proprie informazioni di lavoratrice.
- **Obiettivi.** Comporre i turni negli slot che il Team 2 può pianificare e trovare copertura quando manca una competenza.
- **Bisogni.** Riconoscere gli slot che può scegliere, vedere chi è disponibile per il ruolo richiesto e distinguere gli avvisi dalle richieste che richiedono una decisione.
- **Frustrazioni ipotizzate.** Scoprire tardi che uno slot è stato cambiato dal supervisore oppure lavorare su una copertura ancora in attesa di risposta.
- **Scenario ipotetico.** Anna apre uno slot futuro del Team 2 su Barca A. Nel pannello delle persone non trova un muletista del team disponibile per la fascia. Invia una richiesta al capogruppo di un altro team e verifica lo stato «Inviata». La copertura tramite quella persona dipende dall’accettazione.

| Bisogno concreto | Risposta di PortPlanner | Riferimento |
| --- | --- | --- |
| Distinguere le proprie scelte dalle assegnazioni del supervisore | «Da pianificare» porta agli slot lavorabili della barca affidata. Lo scudo identifica quelli imposti dal supervisore, in cui Anna organizza le persone del suo team. La scelta del team e il blocco degli slot spettano al supervisore. | [Home capogruppo](../03-mockup/svg/65-capogruppo-live-page-1440x900.svg) · [Slot imposto](../03-mockup/svg/66-capogruppo-pagina-2-1-slot-imposto-1440x900.svg) · [Pianifica la barca](../03-mockup/svg/68-capogruppo-maschera-3-0-pianifica-barca-1440x900.svg) |
| Trovare la competenza mancante e seguire l’esito | Il pannello dello slot raggruppa i candidati per ruolo e mostra le indicazioni disponibili per valutarli. «Richiedi dipendenti da altri team» inoltra la richiesta per quello slot al capogruppo destinatario, senza trasferire l’appartenenza della persona. | [Gestione dello slot](../02-progettazione/specifiche-dettagliate.md#capogruppo--21-gestione-team-slot) · [Service blueprint](./service-blueprint.md) |
| Sapere che cosa è cambiato e chi decide in sua assenza | In Avvisi Anna legge gli interventi del supervisore sul team e sulle barche. Durante l’assenza il supervisore può decidere sulle richieste e gli avvisi restano a lei per il rientro. | [Avvisi del team](../03-mockup/svg/76-capogruppo-avvisi-non-letti-1440x900.svg) · [Capogruppo assente](../02-progettazione/specifiche-dettagliate.md#capogruppo-assente) |
| Consultare i propri turni mentre coordina il team | «Per me» riunisce in formato desktop turni, ore, assenze e profilo, così Anna può passare dalla programmazione del team alla propria. | [Specifiche di «Per me»](../02-progettazione/specifiche.md#49-per-me-formato-desktop) |

## Sara Fontana — Dipendente a contratto

- **Profilo e contesto professionale.** Operaia a contratto del Team 2, con un monte settimanale di 36 ore nel seed.
- **Contesto d’uso e dispositivo.** Consulta lo smartphone (mockup 390 × 844) prima di un turno o quando deve organizzare un impegno nei prossimi giorni.
- **Obiettivi.** Sapere quando e dove presentarsi, capire come sono conteggiate le ore e conoscere l’esito delle richieste di assenza.
- **Bisogni.** Trovare giorno, fascia, barca e sito senza passare dalla griglia dei team. Distinguere un turno previsto da uno in corso o segnato come non svolto.
- **Frustrazioni ipotizzate.** Confondere il turno di oggi con quello successivo o prendere un impegno prima di sapere se il permesso è stato approvato.
- **Scenario ipotetico.** Sara apre «Turni» e controlla la fascia e il sito di domani. Dal Profilo chiede un permesso per un altro giorno in cui ha già un turno. Legge l’avviso, invia comunque la richiesta e controlla che risulti in attesa della decisione del supervisore.

| Bisogno concreto | Risposta di PortPlanner | Riferimento |
| --- | --- | --- |
| Trovare il proprio prossimo turno dal telefono | La card «Oggi» e i prossimi turni raggruppati per giorno mostrano fascia, barca, sito e ruolo. I turni sono informativi e l’assegnazione è già visibile senza una risposta di Sara. | [Turni di Sara](../03-mockup/svg/82-dipendente-contratto-turni-390x844.svg) · [Storyboard della consultazione](./storyboard.md#3-il-dipendente-consulta-i-turni-dal-telefono) |
| Capire ore e straordinari | Il riepilogo «Le mie ore» mette le ore della settimana in relazione al monte contrattuale, distingue gli straordinari e mostra lo stato dei singoli turni. | [Le mie ore](../03-mockup/svg/109-dipendente-contratto-ore-390x844.svg) |
| Accorgersi di nuove assegnazioni e ritrovare i dati personali | La campanella segnala le notifiche non lette e porta agli aggiornamenti pertinenti. Il Profilo raccoglie contratto, team e capogruppo in sola lettura. | [Notifiche](../03-mockup/svg/111-dipendente-contratto-notifiche-390x844.svg) · [Profilo](../03-mockup/svg/84-dipendente-contratto-profilo-390x844.svg) |
| Chiedere ferie o permessi e seguirne l’esito | «Le mie assenze» distingue gli stati della richiesta. Nel modulo l’avviso sui turni coinvolti consente di valutare l’impatto prima dell’invio. | [Storyboard della richiesta di assenza](./storyboard.md#4-il-dipendente-chiede-unassenza-dal-telefono) · [Regole sulle assenze](../02-progettazione/specifiche-dettagliate.md#assenze-ferie-permessi-malattia) |

## Luigi Marini — Dipendente a chiamata

- **Profilo e contesto professionale.** Muletista e operaio del Team 3. È a chiamata, senza monte ore settimanale minimo, e l’incarico di capogruppo è riservato ai lavoratori a contratto. Operaio è una mansione implicita che non richiede patente.
- **Contesto d’uso e dispositivo.** Usa lo smartphone (mockup 390 × 844) per comunicare in anticipo i giorni in cui può lavorare e per ricontrollare i turni quando riceve una notifica.
- **Obiettivi.** Dichiarare la disponibilità compatibile con i propri impegni e sapere quali turni sono stati effettivamente assegnati.
- **Bisogni.** Separare i giorni disponibili dalle fasce preferite, riconoscere un turno comunicato con poco anticipo e consultare ore e giornate senza un monte da raggiungere.
- **Frustrazioni ipotizzate.** Scambiare la disponibilità dichiarata per un turno assegnato o vedere troppo tardi un’assegnazione con preavviso breve.
- **Scenario ipotetico.** Luigi seleziona i giorni in cui può lavorare la prossima settimana. Le fasce che preferisce restano nel Profilo. Quando riceve una nuova assegnazione, apre «Turni», controlla giorno, fascia, barca e sito e nota l’etichetta «Preavviso breve».

| Bisogno concreto | Risposta di PortPlanner | Riferimento |
| --- | --- | --- |
| Dichiarare in quali giorni può lavorare | «Disponibilità» presenta una settimana alla volta con un interruttore per giorno e un salvataggio esplicito. È una funzione riservata ai dipendenti a chiamata. | [Disponibilità settimanale](../03-mockup/svg/86-dipendente-a-chiamata-disponibilita-390x844.svg) |
| Comunicare le fasce che preferisce | Nel Profilo la scelta delle fasce orarie è separata dai giorni disponibili. Le preferenze valgono per entrambi i contratti e orientano chi pianifica. | [Preferenze di slot](../03-mockup/svg/88-dipendente-a-chiamata-preferenze-390x844.svg) · [Specifiche](../02-progettazione/specifiche.md#55-preferenze-di-slot-entrambi-i-contratti) |
| Riconoscere il turno assegnato e l’urgenza | I turni personali sono informativi. Per un’assegnazione con anticipo inferiore a 24 ore, la dicitura «Preavviso breve» aiuta a riconoscerla nei turni e nella relativa notifica. | [Turni a chiamata](../03-mockup/svg/85-dipendente-a-chiamata-turni-390x844.svg) · [Preavviso e notifiche](../02-progettazione/specifiche-dettagliate.md#riepilogo-ore-e-straordinari--notifiche-al-dipendente) |
| Consultare le ore e le giornate | «Le mie ore» riporta ore e giornate senza contatori di monte settimanale o straordinario. | [Riepilogo a chiamata](../03-mockup/svg/110-dipendente-a-chiamata-ore-390x844.svg) |

«Un turno al giorno» per i chiamati e «preavviso di 24 ore» sono regole del cliente adottate come avvisi di progetto. Il preavviso breve riguarda entrambi i contratti. La ricerca del gruppo distingue queste scelte dalle disposizioni normative e contrattuali esaminate. [Ricerca sulle regole](../01-ricerca/regole-contrattuali-verificate.md#cosa-dicono-le-fonti) · [Vincoli per i chiamati](../02-progettazione/specifiche-dettagliate.md#vincoli-per-i-chiamati)

## Esigenze comuni e differenze

Tutti devono poter capire che cosa è previsto e riconoscere un cambiamento. Per Mario conta la situazione complessiva dei siti. Per Anna conta il margine di intervento sul proprio team e la distinzione tra avvisi informativi e richieste da decidere. In entrambi i casi il desktop permette di confrontare righe, giorni e slot e di passare dalla griglia al dettaglio. Sul telefono, le schede raggruppate per giorno e la navigazione breve servono a consultare i propri turni quando occorre. Sara usa il riepilogo rispetto al monte contrattuale. Luigi ha in più una voce per dichiarare i giorni disponibili e un riepilogo centrato su ore e giornate. [Scelte del Doppio Rombo](./doppio-rombo.md#2-definizione)
