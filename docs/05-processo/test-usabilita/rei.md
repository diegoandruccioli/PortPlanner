# Test di usabilità sul prototipo — giro di Rei

Resoconto del giro di test della [#34](https://github.com/diegoandruccioli/PortPlanner/issues/34).

## 1. Obiettivi

Verificare se una persona al primo contatto con PortPlanner riesce a cambiare il team gestore di una barca, a richiedere un lavoratore di un altro team, a leggere il prossimo turno e a raggiungere il salvataggio della disponibilità. Il giro cerca soprattutto esitazioni, difficoltà nel trovare le azioni e richieste di aiuto.

## 2. Metodologia

Rei ha raccolto le osservazioni di due sessioni individuali. Il resoconto usa gli identificativi P1 e P2. Gli esiti previsti sono **Completato autonomamente**, **Completato con aiuto** e **Non completato**. I tempi di esecuzione non sono documentati. Le impressioni sono riportate come annotazioni della sessione, senza attribuirle al partecipante come citazioni.

La #24 chiedeva compiti scritti prima del test e comuni ai tre giri. Il giro documentato con il docente era a navigazione libera e su `main` non è stato trovato un protocollo comune successivo. Questo report descrive i quattro compiti del giro di Rei. Il confronto con gli altri giri riguarda i temi emersi. [Issue #24](https://github.com/diegoandruccioli/PortPlanner/issues/24) · [Giro con il docente](./docente.md)

## 3. Prototipo e versione

Il giro riguarda il [prototipo HTML cliccabile](../../03-mockup/prototipo.html), che collega schermate campione e simula alcune azioni. La verifica tecnica di preparazione è stata eseguita sul file presente nella base `3d52bf898010ab0f07198aac4309c039b59b6249`. Il riferimento identifica la copia controllata, mentre nelle note delle due sessioni non è registrata la revisione esatta del file aperto. [README del mockup](../../03-mockup/README.md)

La prova tecnica ha raggiunto il cambio di gestore, l’invio simulato della richiesta, la scheda del prossimo turno e la conferma di disponibilità. Ha rilevato due limiti: il selettore della schermata della barca senza gestore è statico e gli interruttori dei singoli giorni non sono operativi. Queste verifiche riguardano il funzionamento del mockup.

## 4. Partecipanti

| Partecipante | Data della sessione | Dispositivo |
| --- | --- | --- |
| P1 | 20 dicembre, anno non annotato | Computer per tutti i compiti. T3 e T4 nella schermata mobile aperta sul computer. |
| P2 | Non documentata | Computer, comprese le schermate mobile di T3 e T4. |

## 5. Compiti

| Compito | Obiettivo del partecipante | Schermate di riferimento |
| --- | --- | --- |
| **T1 · Supervisore** | Affidare la gestione di una barca a un altro team nel percorso simulato di cambio gestore. | [Scelta del team gestore](../../03-mockup/svg/90-maschera-3-0-scegli-team-gestore-1440x900.svg) · [Cambio confermato](../../03-mockup/svg/92-maschera-3-0-team-gestore-cambiato-toast-1440x900.svg) |
| **T2 · Capogruppo** | Richiedere un lavoratore di un altro team per coprire uno slot. | [Pannello della richiesta](../../03-mockup/svg/67-capogruppo-pagina-2-1-richiedi-dipendenti-1440x900.svg) · [Richiesta inviata](../../03-mockup/svg/156-capogruppo-pagina-2-1-richiesta-inviata-toast-1440x900.svg) |
| **T3 · Dipendente a contratto** | Trovare il prossimo turno e indicare giorno, fascia, barca e sito. | [Turni del dipendente](../../03-mockup/svg/82-dipendente-contratto-turni-390x844.svg) |
| **T4 · Dipendente a chiamata** | Comunicare i giorni disponibili per la settimana successiva e raggiungere la conferma di salvataggio. | [Disponibilità](../../03-mockup/svg/86-dipendente-a-chiamata-disponibilita-390x844.svg) · [Disponibilità salvata](../../03-mockup/svg/87-dipendente-a-chiamata-disponibilita-salvata-toast-390x844.svg) |

## 6. Risultati per partecipante

### P1

| Compito | Esito | Osservazione raccolta |
| --- | --- | --- |
| T1 | Completato autonomamente | Nessuna osservazione specifica sul compito nelle note raccolte. |
| T2 | Completato autonomamente | All’inizio ha esitato nel trovare i comandi, soprattutto nel percorso Capogruppo. Le note non isolano un passaggio preciso. |
| T3 | Completato autonomamente | Ha indicato «GIO 19 NOV», fascia 12–18, Barca A, Sito 1. Ha riportato anche Team 2, capogruppo A. Conti e ruolo Operaio. |
| T4 | Completato autonomamente | Ha indicato a voce i giorni disponibili perché gli interruttori erano statici, poi ha premuto «Salva disponibilità». |

Dopo aver capito il meccanismo di navigazione del prototipo, P1 ha proseguito autonomamente. Nelle note non sono documentati errori, richieste di aiuto o suggerimenti durante il compito.

### P2

| Compito | Esito | Osservazione raccolta |
| --- | --- | --- |
| T1 | Completato autonomamente | L’assegnazione del team è risultata comprensibile. |
| T2 | Completato autonomamente | Breve esitazione nell’individuare il comando per richiedere un lavoratore. |
| T3 | Completato autonomamente | Ha individuato facilmente le informazioni del prossimo turno. |
| T4 | Completato autonomamente | La selezione dei giorni e il salvataggio sono risultati comprensibili secondo le note. La modalità concreta di svolgimento di T4 non è documentata. |

Non sono stati forniti aiuti. L’impressione generale annotata è di una navigazione intuitiva, soprattutto nelle schermate del dipendente, con un possibile margine di miglioramento nella riconoscibilità dei comandi del capogruppo.

## 7. Problemi emersi

| Compito e schermata | Osservazione | Interpretazione da verificare |
| --- | --- | --- |
| **T2 · Gestione dello slot del capogruppo (2.1)** | P2 ha esitato brevemente nella ricerca del comando «Richiedi dipendenti da altri team». P1 ha esitato nel percorso Capogruppo, con un punto preciso non documentato. Entrambi hanno completato il compito autonomamente. | Il comando potrebbe essere poco riconoscibile al primo passaggio. Per P1 può aver inciso anche la familiarità iniziale con la navigazione del mockup. Le note non identificano la causa. |
| **T4 · Disponibilità** | P1 ha verbalizzato i giorni e poi ha azionato il salvataggio simulato. La modalità di P2 non è documentata. | Gli interruttori statici sono un limite del prototipo. Il giro dà indicazioni sulla comprensibilità del percorso, con evidenza insufficiente sull’uso dei singoli interruttori. |

## 8. Aspetti positivi

- Entrambi hanno completato autonomamente i quattro compiti.
- Nelle note di P2 il cambio del team gestore è comprensibile e le informazioni del prossimo turno sono facili da trovare. P1 ha riportato i quattro dati richiesti per T3.
- P1 ha raggiunto il salvataggio di T4 usando la verbalizzazione per i giorni. Anche per P2 il percorso è stato riportato come comprensibile, con la modalità concreta non documentata.

## 9. Miglioramenti da valutare nella #50

| Priorità di verifica | Proposta | Evidenza da cercare |
| --- | --- | --- |
| **T2 · Gestione dello slot** | Verificare se etichetta, posizione o risalto di «Richiedi dipendenti da altri team» aiutano a trovare l’azione al primo tentativo. | Osservare dove l’utente cerca il comando e se lo riconosce senza suggerimenti. |
| **T4 · Disponibilità** | Ripetere il compito in un ambiente con interruttori operativi, esplicitando la modalità di prova nel protocollo. | Osservare la scelta dei giorni e il riconoscimento del salvataggio, distinguendo le due azioni. |

Sono ipotesi e verifiche da discutere nella [#50](https://github.com/diegoandruccioli/PortPlanner/issues/50).

## 10. Limiti del test

Le due sessioni danno indicazioni qualitative. Il campione e il livello di dettaglio delle note limitano il confronto fra i partecipanti e con il giro del docente. La data di P2 e la modalità di svolgimento di T4 per P2 non sono documentate. Entrambe le prove hanno usato il computer anche per le schermate mobile, quindi l’interazione su uno smartphone fisico resta da verificare. Il prototipo usa schermate campione, può mostrare dati non coerenti tra viste e simula interazioni come il trascinamento tramite clic. Queste note descrivono il test sul prototipo. Una prova dell’applicazione reale resta una verifica distinta.

## 11. Collegamento con personas e customer journey

Le [personas](../personas.md) e le [customer journey](../customer-journey.md) danno il contesto dei quattro compiti, mantenendo distinti i ruoli dimostrativi e i partecipanti. T1 raccoglie un riscontro sul cambio del team gestore per Mario. T2 evidenzia un punto da approfondire nella fase in cui Anna deve trovare come inviare la richiesta. T3 riguarda la lettura delle informazioni del turno di Sara. T4 riguarda il passaggio dalla dichiarazione al salvataggio della disponibilità di Luigi, entro i limiti del mockup.
