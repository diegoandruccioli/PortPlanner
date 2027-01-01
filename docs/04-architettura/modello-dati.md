# Modello dei dati

Analisi del modello di dominio del Core (`src/PortPlanner`). Parte dalle [specifiche](../02-progettazione/specifiche-dettagliate.md) e dal [piano sul template](./template-e-adattamento.md). Le scelte numerate come "D1…" sono decisioni prese dal gruppo.

## Decisioni

| # | Decisione |
|---|---|
| D1 | Il login passa da una tabella `Utente` separata. Il Supervisore ha solo l'`Utente`; ogni lavoratore ha `Utente` e `Dipendente` collegati. |
| D2 | I ruoli Gruista, Muletista, Operaio sono un `enum` nel codice. |
| D3 | Il seed calcola le date a partire da oggi, così la demo è coerente in qualsiasi giorno. |
| D4 | Il seed contiene circa 25 lavoratori e 5 team. |
| D5 | Il contratto ha data di inizio e data di fine (vuota = indeterminato). |
| D6 | La barca ha anche tipo e quantità di merce. |
| D7 | Il Core ha un progetto di test xUnit, con un test sul seed. |
| D8 | `QuantitaMerce` è espressa in tonnellate. |
| D9 | Tutti gli utenti del seed hanno la stessa password di prova (demo). |
| D10 | `Utente` ha `Nome` e `Cognome`; `Dipendente` li legge dall'`Utente` collegato. Così anche il Supervisore ha un nome da mostrare. |
| D11 | Lo stato della patente ha tre valori calcolati: Valida, In scadenza (entro 30 giorni) e Scaduta. |
| D12 | Le date (`Arrivo`, `Partenza`, `Data`, scadenze, contratto) sono `DateOnly`. |
| D13 | Su un sito la partenza di una barca precede l'arrivo della successiva: mai lo stesso giorno. |
| D14 | `TipoMerce` è un `enum`. |
| D15 | Al login il cookie contiene i claim `Profilo`, `DipendenteId` e `TeamId` (se esiste). A ogni richiesta i claim vengono ricalcolati: se cambiano capogruppo, team o nome, il cookie si aggiorna senza un nuovo accesso. |
| D16 | Il seed ha sette barche (D ed E arrivano dopo 7 giorni, F e G dopo la seconda settimana per la vista a 31 giorni), nessuno storico, e la griglia del Team 2 su Barca A identica alle specifiche. |
| D17 | `DataGenerator.Initialize(context, oggi)` riceve la data: l'app passa quella di sistema, i test una fissa. Il seed parte da `Startup` all'avvio, non dal costruttore del `DbContext`, così i test dei modelli partono da un database vuoto. |
| D18 | `SlotNonLavorativo` appartiene alla barca, non a un team: la chiave è barca, data e slot. Cambiando il team gestore i blocchi restano; un'assegnazione del supervisore in uno slot bloccato vince e il blocco resta. |
| D19 | Il tempo di lavoro è continuo: gli slot contigui di una persona, anche a cavallo di mezzanotte, formano un **blocco**. Un blocco da 2 o più slot è l'avviso "turni consecutivi", con le ore reali (12, 18, 24 h). |
| D20 | Il riposo di 11 ore si misura **tra blocchi**: avviso se tra la fine di un blocco e l'inizio del successivo passano meno di 11 h. Dentro un blocco non c'è riposo da misurare. |
| D21 | Gli avvisi di riposo e di turni consecutivi hanno sempre gravità Normale; Forte è riservata a ferie, malattia e contratto scaduto. 18 e 24 h di fila restano un punto aperto. |
| D22 | La validazione guarda i turni della persona su ogni sito e ogni team (il vincolo è sulla persona) e ignora le `AssegnazionePersona` con `NonSvolto`. Il turno da valutare si aggiunge a quelli esistenti senza contarlo due volte. |
| D23 | Il capogruppo è sempre un lavoratore a contratto. È un blocco, da controllare nei servizi dei team e del cambio contratto. |
| D24 | Lo straordinario si calcola per settimana (lunedì–domenica) sulle ore oltre il monte e conta nella data del turno che lo produce. `Dipendente` ha un saldo iniziale (`StraordinariPregressi`) valido solo per `AnnoStraordinariPregressi`: serve perché il seed non ha storico. |
| D25 | Un riposo settimanale dura 35 h (24 più le 11 giornaliere) e può cadere in qualunque giorno: al porto si lavora anche il sabato e la domenica. Una pausa più lunga ne vale uno ogni 35 h. In ogni finestra di 14 giorni che contiene il turno ne servono 2: una pausa a cavallo del bordo conta se almeno 24 h per riposo cadono nella finestra. Avviso anche oltre 10 giorni lavorati di fila. |
| D26 | Lavoratore notturno è chi ha un turno 0–6 nella finestra di 14 giorni; la media si calcola sui soli giorni lavorati. Basta una finestra oltre le 8 h per l'avviso. |
| D27 | Ai chiamati non si applicano monte ore, straordinari, riposo settimanale e lavoro notturno. |
| D28 | Le ore con richiesta in attesa sono un valore separato da quelle confermate. Finché non esiste `Richiesta` l'elenco dei turni in attesa è vuoto. |
| D29 | Una `Richiesta` conserva richiedente, destinatario, decisore e stato. Gli slot si interpretano nel fuso `Europe/Rome`; è effettivamente in attesa solo prima dell'inizio dello slot. La scadenza si calcola in lettura dall'istante corrente, senza scrivere lo stato o inviare avvisi. |
| D30 | `Annullata` distingue una richiesta in attesa resa inutile dalla rimozione dello slot da `Ritirata`, scelta del richiedente. Le annullate non contano nelle ore con richieste; il ripristino riapre le pendenti solo prima dell'inizio e ricollega le accettate solo se la persona è nuovamente assegnata. |
| D31 | `Assenza` ha un periodo a giorni interi inclusivo e conserva stato, motivo del rifiuto e decisore. Ferie e permessi non si sovrappongono a un'altra assenza in attesa o approvata; la malattia, registrata dal supervisore già approvata, può sovrapporsi e resta visibile. Approvare non modifica i turni: quelli non ancora iniziati diventano scoperture. |
| D32 | Una richiesta conserva `TeamRichiedenteIdStorico` e `TeamRichiedenteNomeStorico`; `TeamRichiedenteId` è il riferimento operativo nullable. Eliminando un team, il riferimento operativo viene azzerato senza cancellare la richiesta. L'eliminazione attende che siano risolte le richieste future modificabili. |
| D33 | `AssegnazionePersonaIdStorico` e `AssegnazioneDipendenteIdStorico` conservano la prima assegnazione e il lavoratore sulla richiesta come valori scalari, indipendenti dalla FK operativa. |
| D34 | L'eliminazione di un team esegue un'archiviazione logica (`Team.DataArchiviazione`): i membri e la barca gestita vengono scollegati operativamente, ma il record `Team` resta per lo storico. Usando `RichiesteTempo.InizioSlot(Data, Slot)`, gli slot già iniziati (`<= istante`) e le relative `AssegnazionePersona` restano intatti per non alterare ore lavorate e straordinari; gli slot futuri (`> istante`) vengono liberati. Il team archiviato è escluso dalle funzioni operative ma resta leggibile nello storico della 2.0 e 2.1 in sola lettura; l'Undo lo riattiva senza duplicare i turni passati. |
| D35 | Cambio contratto: si conserva solo l'ultimo cambio; dopo il cambio gli straordinari si contano dai turni dalla data del cambio; uscendo da "a contratto" il saldo dell'anno si congela in `StraordinariPregressi` e `AnnoStraordinariPregressi`, uscendo da "a chiamata" restano come sono. |
| D36 | Gli avvisi forti (assenza approvata, contratto scaduto o non iniziato) e le regole dei chiamati (un turno al giorno, disponibilità non dichiarata) sono calcolati solo da `ValidazioneService`; la disponibilità manca se il giorno non ha una riga o ha `Disponibile = false`. Per ogni nuova assegnazione, anche a contratto, meno di 24 ore di preavviso generano un avviso normale, non bloccante. Conta per l’ordine dei candidati della 2.1. Il contratto scaduto o non iniziato ha una sola definizione, `ContrattoDiLavoro` in `Services/Shared`, usata anche dalle anomalie dell'anagrafica (stessi testi, stessa fine inclusiva); l'assenza che vale in un giorno è sempre `Prevalente()`: prima la malattia, poi quella che finisce più tardi. |
| D37 | D20. In 2.1 chi entra per aggiunta o sostituzione riceve come `AssegnatoIl` l’istante del comando. In 2.0 lo stesso istante vale per tutti i nuovi membri del team. Chi resta e chi rientra con «Annulla» conserva il valore originale, anche se nullo. D21. In 3.0 tutti i membri effettivamente inseriti ricevono lo stesso istante della scelta. Per le richieste vale l’istante di accettazione. Una nuova accettazione dopo «Annulla» registra un nuovo istante. Il ripristino dello slot ricollega invece la richiesta alla persona ricreata conservando la data originale. Un eventuale «Sposta turno» farà ripartire il preavviso. `RegoleContrattuali.MostraPreavvisoBreve` confronta l’inizio con l’istante storico per entrambi i contratti. Vale sotto le 24 ore, anche a turno iniziato, mai senza data o dalla fine del turno. L’app mostra il badge in «Oggi», «Prossimi turni» e nelle due notifiche di assegnazione. |
| D38 | Regola unica delle notifiche di turno: chi entra riceve «Nuovo turno assegnato» se appartiene al team dello slot, altrimenti «Aggiunta al Team X per uno slot» (`AggiuntaAdAltroTeamPerSlot`, anche senza team). Chi esce riceve «Turno tolto», una notifica per persona e per turno, in tempo reale (SignalR). Valgono per il supervisore e per il capogruppo che agisce sul suo team. Percorsi coperti: aggiungere, togliere o sostituire una persona (2.1), mettere un team in uno slot o sostituirlo (2.0: «Turno tolto» a chi esce, «Nuovo turno assegnato» a chi entra, nessuna notifica a chi resta), togliere il team, bloccare uno slot non lavorativo che ha un turno scelto dal capogruppo, bloccare la barca e cambiare il gestore (3.0). Il dettaglio inizia sempre con giorno, fascia, barca e sito per identificare lo slot in «Annulla». Le due notifiche di ingresso aggiungono «Preavviso breve» se dovuto. Esempio di rimozione (per esempio «Mar 17 nov · 6 – 12 · Barca A · Sito 1 · è stato annullato»). Non generano «Turno tolto»: le assenze (il turno resta come scopertura), il cambio contratto, l'eliminazione del lavoratore e il blocco di uno slot con un turno del supervisore (le persone restano assegnate). Con «Annulla» valgono solo le notifiche create da quell'azione, per lo stesso slot e per le persone coinvolte: la non letta si cancella; se già letta resta e ne parte una di correzione, una sola anche se «Annulla» si ripete («Turno tolto» letto: «Nuovo turno assegnato · ripristinato dopo annullamento»; entrambe le notifiche di ingresso già lette generano «Turno tolto»). «Turno modificato» non viene generata: manca un'azione «Sposta turno», e lo spostamento di un lavoratore tra team ha già «Cambio team». Il tipo resta nell'elenco per quando esisterà. D21. Anche la scelta dello slot e l’accettazione generano notifiche di ingresso con barca, giorno, fascia e data di assegnazione. Il ritiro della scelta invia «Turno tolto». Per annullare una scelta si usano gli ID salvati e i destinatari del turno corrente verificato. Per annullare un’accettazione si identifica la notifica tramite `DecisioneRichiestaId` e si applica la stessa regola di lettura. Se manca la notifica storica si invia «Turno tolto». Restano aperti archiviazione e spostamento che svuota il team. |
| D39 | Nelle griglie della Home e della Pianificazione (supervisore e capogruppo) le colonne dei giorni non feriali hanno uno sfondo diverso, su indicazione del docente. Non feriale è il sabato, la domenica e le **festività nazionali italiane**: Capodanno, Epifania, Pasqua, Lunedì dell'Angelo, 25 aprile, 1 maggio, 2 giugno, Ferragosto, Ognissanti, Immacolata Concezione, Natale, Santo Stefano. Pasqua si calcola ogni anno; il calendario è la classe statica `Calendario` (`Infrastructure/Calendario.cs`), senza entità né migrazione. Un solo colore per tutti: indaco chiaro (`$indigo-100`), famiglia che il resto del progetto non usa (blu = team e «Oggi», ciano = deciso dal capogruppo, grigi = altro team e non lavorativo, giallo = anomalie, rosso = errori). Lo sfondo copre l'intestazione, la riga delle barche e le celle **senza uno stato**: le celle con uno stato (team scelto, imposto, altro team, non lavorativo, da scegliere) mantengono il loro colore. Nei siti attenuati del capogruppo il grigio si mescola con l'indaco. «Oggi» in un giorno non feriale ha l'intestazione blu e il corpo indaco. Per i **festivi** (anche se cadono di sabato o domenica) l'intestazione ha l'icona calendario, il nome della festa nel tooltip e un testo per i lettori di schermo; sabato e domenica si leggono dalla sigla «Sab» e «Dom». Il patrono del porto non è incluso e i festivi non cambiano le regole contrattuali (vedi «Punti aperti» di `specifiche-dettagliate.md`). |
| D40 | «Segna come non svolto» (#118): il supervisore segna una persona su un turno già iniziato (inizio dello slot <= adesso, quindi passato o in corso) dal menu ⋯ della tabella «Turni» del riepilogo ore; un turno futuro è rifiutato dal servizio e non mostra la voce. Imposta `AssegnazionePersona.NonSvolto`; ore, straordinari, turni consecutivi e riposo di 11 h lo escludevano già (D22) e non cambiano. La conferma 106 mostra le ore prima e dopo (settimana e mese, calcolate dal server). Il dipendente riceve «Correzione delle tue ore» (`TipoNotifica.CorrezioneOre`, tempo reale) con link a «Le mie ore» (`/Dipendente/Ore`); anche le notifiche storiche con link al profilo aprono questa pagina. «Annulla» del toast rimette `NonSvolto` a falso e segue la regola di D38: la notifica non letta si cancella; se già letta resta e ne arriva una di ripristino («ripristinato come svolto»), una sola. Chi ha un turno non svolto non risulta più occupato in un altro sito nello stesso slot (come per D22: il turno non conta). Se la persona è il capogruppo riceve la notifica come le altre persone; nessun altro viene avvisato. Un turno non svolto resta nell'elenco storico del lavoratore (`Anagrafica.Turni.Queries.cs`). Il badge è grigio con icona e testo, non rosso. |

## Il database in memoria non fa rispettare i vincoli

`UseInMemoryDatabase` ignora indici univoci, chiavi esterne obbligatorie e vincoli di integrità. Quindi le regole del dominio ("un solo team per slot", "la stessa persona non può stare in due siti nello stesso slot") **vanno controllate nei servizi** (Command e validazione), non delegate a EF. Un test sul seed verifica che i dati di partenza le rispettino.

## Profili e accesso

- Profilo **Supervisore**: `Utente.IsSupervisore = true`, nessun `Dipendente`.
- Profilo **Capogruppo**: non è un campo. Un `Dipendente` è capogruppo se compare in `Team.CapogruppoId`.
- Profilo **Dipendente**: tutti gli altri lavoratori.
- Il profilo si calcola al login (`CheckLoginCredentialsQuery`, enum `Profilo`) e finisce nel cookie: `ClaimTypes.Role` contiene il profilo, più `ClaimTypes.Name` (nome e cognome), `PortPlanner.DipendenteId` e `PortPlanner.TeamId` e `PortPlanner.TeamNome` (assenti per chi non li ha). Il nome del team compare nella barra laterale del capogruppo. Il menu cambia di conseguenza. A ogni richiesta (`AccountCollegatoQuery`) i dati vengono riletti; un account che non può più usare l'app viene scollegato.
- Se cambia il capogruppo o il team di una persona, il suo cookie resta com'era finché non rientra (D15). Un cookie senza profilo, come quelli emessi prima di questa regola, porta a un nuovo login.
- Email e password errate, o un account che non è né supervisore né lavoratore, danno lo stesso messaggio ("Email o password errate"): non si capisce quali email esistono. L'email si confronta senza maiuscole né spazi.
- Le pagine del Supervisore e del Capogruppo stanno in due aree (`Areas/Supervisore`, `Areas/Capogruppo`). Il controller base di ogni area ha `[Authorize(Roles = ...)]` con le costanti `Profili.Supervisore`, `Profili.Capogruppo` e `Profili.Dipendente`. Ogni profilo apre solo la propria area: il supervisore non apre le pagine del capogruppo.
- Chi apre una pagina di un altro profilo arriva ad "Accesso negato" (risposta 403): "Questa pagina non è disponibile per il profilo ...", con il menu del proprio profilo e il pulsante "Torna alla home". Chi non è collegato va al login.
- Dopo il login si passa da `Dashboard/Index`, che manda Supervisore e Capogruppo alla loro home. Il Dipendente resta sulla pagina provvisoria finché non c'è l'app mobile.
- L'indirizzo di ritorno dopo il login (`returnUrl`) si segue solo se è interno all'app.
- Il Supervisore accede dalla stessa pagina di login degli altri, con email e password. Non esiste registrazione: gli account nascono dal seed. Il Supervisore non è un lavoratore: non ha turni, non è in nessun team e non può essere capogruppo.

## Entità

Gli identificatori sono `Guid`, come nel template.

### Accesso e anagrafica

**`Utente`**: `Id`, `Email` (univoca), `PasswordHash`, `Nome`, `Cognome`, `IsSupervisore`.
La password è SHA-256 senza sale, come nel template: va bene solo per la demo.

**`Dipendente`**: `Id`, `UtenteId` (nome, cognome ed email stanno sull'`Utente`), `Telefono`, `TipoContratto` (`AContratto`, `AChiamata`), `OreSettimanali` (36 o 38; vuoto per i chiamati), `DataInizioContratto`, `DataFineContratto` (opzionale), `RuoloPrincipale`, `TeamId` (opzionale), `StraordinariPregressi`, `AnnoStraordinariPregressi` (saldo iniziale, D24).
- Un solo team per lavoratore.
- Le ore settimanali sono obbligatorie per chi è a contratto.

**`DipendenteRuolo`**: `DipendenteId`, `Ruolo`. I ruoli abilitati oltre al principale. L'Operaio è implicito: non richiede patente e lo può fare chiunque.

**`Patente`**: `DipendenteId`, `Tipo` (`Gru`, `Muletto`), `Scadenza`. Nessuna riga = non posseduta. Lo stato si calcola dalla scadenza (`StatoAl(oggi)`): **Scaduta** dal giorno dopo la scadenza, **In scadenza** negli ultimi 30 giorni (scadenza compresa), altrimenti **Valida** (D11).

**`Team`**: `Id`, `Nome`, `Versione`, `DataArchiviazione` e `CapogruppoId`. Un team attivo ha sempre un capogruppo tra i membri. Se il capogruppo di un team archiviato viene eliminato, il riferimento operativo viene svuotato e `CapogruppoStorico` mantiene il nome per i turni storici.

### Siti e barche

**`Sito`**: `Id`, `Nome`, `Ordine`. Quattro siti fissi, una gru ciascuno.

**`Barca`**: `Id`, `Nome`, `SitoId`, `Arrivo` (`DateOnly`), `Partenza` (`DateOnly`), `TipoMerce` (`enum`: Container, RinfuseSolide, RinfuseLiquide, MerciVarie, Rotabili, ProdottiForestali), `QuantitaMerce` (in tonnellate, intero).
- Una barca sta su un solo sito.
- Blocchi veri, da controllare nel servizio: la partenza non precede l'arrivo; su un sito la partenza di una barca **precede** l'arrivo della successiva, mai lo stesso giorno (D13).

### Pianificazione

**`Slot`** (`enum`): `Dalle0Alle6`, `Dalle6Alle12`, `Dalle12Alle18`, `Dalle18Alle24`. Ogni slot vale 6 ore; `OraInizio()` e `OraFine()` danno gli estremi (0–6, 6–12, 12–18, 18–24).

**`GestioneBarca`** (livello 3.0): `BarcaId` (è la chiave: una gestione per barca), `TeamGestoreId` (opzionale). Un team gestisce la barca per tutto il periodo e il capogruppo sceglie quando lavorare.

**`AssegnazioneTeam`** (livello 2.0): `Id`, `BarcaId`, `Data`, `Slot`, `TeamId`, `Origine` (`Supervisore` = imposto, `Capogruppo` = scelto nella gestione).
- Un solo team per barca, data e slot. Il servizio cerca l'assegnazione per questi tre campi e serializza lettura e scrittura con `TeamMutationGate`. L'indice univoco esplicito è stato rimosso con la #228.
- L'assegnazione imposta dal supervisore prevale su quella del capogruppo e non si contesta.
- Lo stesso team può lavorare nello stesso slot su siti diversi, con persone diverse.

**`SlotNonLavorativo`**: `BarcaId`, `Data`, `Slot`. Slot di una barca in cui il team gestore non deve lavorare, deciso dal supervisore (3.0 per il team gestore, 2.0 dal menu dello slot). Non ha un `Id` né un team: la chiave è l'insieme di barca, data e slot (D18).
- Un giorno bloccato sono quattro righe, una per slot; "Ripristina giorno" le toglie.
- Il blocco appartiene alla barca: se cambia il team gestore, i blocchi restano.
- Il capogruppo gestore non può scegliere uno slot bloccato, ma pianifica liberamente gli altri.
- Il supervisore può comunque inserire un team (anche diverso dal gestore) in uno slot bloccato con una `AssegnazioneTeam` di origine `Supervisore`: l'assegnazione puntuale vince e la riga di blocco resta. Se l'inserimento viene tolto, lo slot torna bloccato.

**`AssegnazionePersona`** (livello 2.1): `Id`, `AssegnazioneTeamId`, `DipendenteId`, `Ruolo`, `AssegnatoIl` (`DateTimeOffset?`, D37), `NonSvolto` (il supervisore segna un turno passato come non lavorato).
- La stessa persona non può stare in due siti nello stesso slot: è un blocco vero, da controllare nel servizio.
- Un lavoratore fa un solo ruolo per slot.

### Annullamento delle operazioni Team R2

`TeamMutationGate` serializza i comandi Team, Richieste e Pianificazione che lo acquisiscono. Le query possono osservare uno stato parziale. Le precondizioni vengono rivalutate sotto il gate e gli slot si verificano secondo le regole della Pianificazione. Il token è in memoria, associato al supervisore, monouso e valido 8 secondi. Il toast resta visibile fino a circa 6 secondi entro la validità residua del token. Registrazione, invalidazione e acquisizione definitiva avvengono sotto il gate. Ogni nuova modifica o ripristino assegna una nuova versione al team, così il ritorno agli stessi valori non rende valido un vecchio snapshot.

Ogni assegnazione futura liberata conserva nello snapshot la versione dello slot dopo l’eliminazione; gli slot storici conservati non sono toccati e non alterano i contatori ABA. Il gate mantiene in memoria un contatore per barca, data e fascia. I comandi che cambiano assegnazione, occupazione o blocco rileggono lo store con contesti indipendenti e confrontano lo stato prima e dopo ciascun salvataggio, nella stessa acquisizione del gate. Avanzano le versioni dei soli slot cambiati, anche dopo una scrittura parziale verificabile. Se il confronto è indeterminato, avanzano le versioni degli slot coinvolti e registrano il guasto nei log. Una scrittura fallita con stato verificato invariato conserva la versione e i token validi. Il confronto avviene a ogni comando, quindi un’assegnazione seguita da una rimozione avanza la versione due volte. L’Undo dell’eliminazione rifiuta una versione diversa anche quando lo slot è tornato libero. Gli slot estranei allo snapshot non influiscono.

Il limite di atomicità di EF Core InMemory resta aperto. Le precondizioni proteggono dai conflitti rilevati prima della scrittura. Un errore in `SaveChangesAsync` può lasciare modifiche parziali e anche una compensazione potrebbe fallire. In caso di errore si confrontano le righe lette dallo store con i valori iniziali e quelli attesi. Uno stato verificato determina l’esito mostrato all’utente. Se lo stato è parziale oppure la verifica fallisce, l’esito è indeterminato, il token viene invalidato e la diagnostica resta nei log.

### Richiesta e storico delle assegnazioni

**`Richiesta`**: `Id`, `DipendenteId`, `BarcaId`, `Data`, `Slot`, `Ruolo`, `TeamRichiedenteId` (nullable, riferimento operativo), `TeamRichiedenteIdStorico` e `TeamRichiedenteNomeStorico` (identità del team al momento dell'invio), `RichiedenteId`, `DestinatarioId`, `Stato`, `DecisoreId`, `DecisaIl`, `AssegnazionePersonaId` (riferimento operativo nullable), `AssegnazionePersonaIdStorico` e `AssegnazioneDipendenteIdStorico`.

Lo storico viene registrato alla prima accettazione o, per le righe legacy ancora collegate, prima del distacco dell’assegnazione. Le successive accettazioni e gli Undo preservano lo snapshot originale. Se una richiesta legacy punta a un’assegnazione già rimossa, conserva l’ID dell’assegnazione, lascia sconosciuto il lavoratore e azzera il riferimento operativo. Quando anche quel riferimento era già stato azzerato, l’identificativo originale non è più ricostruibile. Lo storico sopravvive alla scadenza del token e alla ricreazione di contesti e servizi sullo stesso store. Un riavvio del processo ricrea lo store InMemory, quindi perde i record effimeri, compreso lo storico.
- Il richiedente è un `Utente` (capogruppo o supervisore); il destinatario è il capogruppo del team attuale della persona, oppure il supervisore se non ha team. Il supervisore può decidere al posto del destinatario.
- Se il team richiedente viene eliminato, il riferimento operativo diventa nullo; ID e nome storici restano. Le richieste `InAttesa`, `Accettata` o `Rifiutata` con slot futuro impediscono l'eliminazione. Una `InAttesa` con slot iniziato resta tale nei dati e non impedisce l'eliminazione; rimuovendo l'ultimo membro non viene trasformata in `Annullata`.
- Gli stati sono `InAttesa`, `Accettata`, `Rifiutata`, `Ritirata` e `Annullata`. Quando lo slot inizia, la lettura mostra una richiesta ancora `InAttesa` come `Rifiutata` (scaduta), senza modificare lo stato persistito e senza generare avvisi. Accettare crea l'`AssegnazionePersona` nello slot e nel team richiedente; annullare l'accettazione la rimuove e riporta la richiesta in attesa finché lo slot non è iniziato. Annullare una decisione è consentito solo al decisore registrato o a un supervisore.
- `Richiesta.DecisioneId` identifica una singola accettazione o un singolo rifiuto. Gli avvisi salvati con la decisione conservano lo stesso valore in `Avviso.DecisioneRichiestaId`, usato dall'annullamento per ritirare solo quegli avvisi. I campi sono facoltativi per gli altri tipi di avviso e per le decisioni precedenti.
- L'inizio è `Data` più `Slot.OraInizio()`, interpretato nel fuso `Europe/Rome` tramite `RichiesteTempo.InizioSlot`. Se l'istante corrente è uguale o successivo all'inizio, la richiesta non è effettivamente in attesa: non si può decidere o ritirare, non conta nelle ore con richieste né nel badge e si visualizza tra le rifiutate.
- Una richiesta pendente dello stesso team per la stessa persona, data e slot è un doppione anche se riguarda un'altra barca; non si crea se la persona è già assegnata nello slot. La richiesta pendente di un altro team per la stessa persona e slot genera invece un avviso, non un blocco.
- `AnnullaRichiesteSlotCommand` riceve barca, data, slot e team richiedente e, facoltativamente, `DipendenteId` per limitare l'operazione a una persona: porta le richieste in attesa selezionate a `Annullata`, scollega le accettate lasciandole `Accettata` e restituisce gli ID toccati. Il servizio conserva lo snapshot della prima assegnazione e azzera esplicitamente la navigazione `AssegnazionePersona` e la FK `AssegnazionePersonaId`. Con la #228 EF inferisce una relazione molti-a-uno, priva dell'indice univoco precedente.
- L'eliminazione definitiva del lavoratore annulla le richieste pendenti che lo coinvolgono e scollega le FK verso il dipendente, l'account e le assegnazioni rimosse. `DipendenteIdStorico` mantiene l'identità della persona richiesta senza imporre un legame verso un record eliminato.
- `RipristinaRichiesteSlotCommand` riceve gli ID e l'istante: riporta in attesa le annullate solo prima dell'inizio dello slot e ricollega le accettate a una nuova `AssegnazionePersona` solo se la persona è tornata nello stesso slot del team richiedente. Entrambi i ripristini richiedono che il team operativo esista ancora. I comandi 2.0 e 2.1 mantengono il gate anche durante queste operazioni; le scritture sulle assegnazioni condividono il contatore dello slot con l’Undo Team.

**`Assenza`**: `Id`, `DipendenteId`, `Tipo` (`Ferie`, `Permesso`, `Malattia`), `Dal`, `Al` (`DateOnly`, fine inclusa), `Motivo` (opzionale), `Stato` (`InAttesa`, `Approvata`, `Rifiutata`), `MotivoRifiuto` (opzionale), `DecisoreId` (opzionale), `DecisaIl` (opzionale).
- `Al` non può precedere `Dal`. Il dipendente richiede ferie o permessi; il supervisore li approva o rifiuta. Il rifiuto può avere un motivo.
- Solo il supervisore registra la malattia, che nasce approvata e registra lui come decisore. Un'assenza in attesa o approvata impedisce una nuova richiesta di ferie o permesso sovrapposta; un'assenza rifiutata non impedisce la richiesta. La malattia può sovrapporsi a un'altra assenza.
- `AnnullaDecisioneAssenzaCommand` riceve lo snapshot dello stato prima e dopo la decisione. Solo il supervisore che ha deciso può annullarla, se lo stato corrente coincide con quello successivo: il comando ripristina lo stato precedente e cancella decisore, data e motivo del rifiuto. L'annullamento è monouso: una seconda esecuzione dello stesso snapshot viene rifiutata.
- L'approvazione restituisce le `AssegnazionePersona` della persona nel periodo il cui slot non è ancora iniziato. Le assegnazioni restano invariate e diventano scoperture; la query dei turni esclude quelle con `NonSvolto`.
- La query dei capogruppi assenti restituisce team e giorno solo se il capogruppo ha un'assenza approvata e il team ha almeno un turno assegnato quel giorno.

### Avvisi e notifiche

`Avviso` è un messaggio informativo per il capogruppo, collegato a `Dipendente` tramite `CapogruppoId`; `Notifica` è un messaggio personale per il dipendente, collegato tramite `DipendenteId`. Entrambe hanno `Tipo`, `Titolo` obbligatorio (120 caratteri), `Dettaglio` facoltativo (500 caratteri), `Link` relativo facoltativo, `Letto` e `Data` (`DateTimeOffset`). Non prevedono risposte. Per le assenze del dipendente `TipoNotifica` distingue `FerieApprovate`, `PermessoApprovato`, `FerieRifiutate`, `PermessoRifiutato`, `MalattiaRegistrata` e `DecisioneAnnullata`.

Per `NuovoTurno` e `AggiuntaAdAltroTeamPerSlot`, `Notifica` conserva anche `BarcaTurnoId`, `GiornoTurno` e `SlotTurno` facoltativi. Il testo da solo non identifica l’anno o barche omonime. Il servizio cerca nei turni attivi del solo destinatario la stessa barca, giorno e fascia con `AssegnatoIl` uguale a `Notifica.Data`. Una nuova assegnazione in un altro istante non riattiva il badge di quella rimossa. «Annulla» può ricreare la riga con un altro ID conservando l’istante originale. Le notifiche storiche senza riferimenti e quelle di ripristino mantengono il testo senza badge. La presentazione del ripristino resta da concordare. Il dettaglio persistito e il prefisso usato da D38 restano invariati.

### Disponibilità e preferenze

- `DisponibilitaGiorno` registra la disponibilità di un dipendente a chiamata per una singola data (`DipendenteId`, `Data`, `Disponibile`). La settimana è identificata dal lunedì e comprende sette righe, da lunedì a domenica. La chiave univoca è `(DipendenteId, Data)`.
- `PreferenzaSlot` registra uno slot preferito (`DipendenteId`, `Slot`) per entrambi i tipi di contratto. Non esistono preferenze di sito. La chiave univoca è `(DipendenteId, Slot)`.
- Entrambe le entità hanno una relazione verso `Dipendente`; il servizio controlla le chiavi univoche anche con il database InMemory, che non applica gli indici.
- Un'assenza approvata rende il giorno non disponibile e non modificabile; un turno assegnato lo rende disponibile e non modificabile. Le settimane passate si possono leggere ma non salvare. In questa issue il supervisore non modifica la disponibilità.

### Rimandate alle loro schermate

- Storico del contratto: si conserva soltanto l'ultimo cambio nel `Dipendente`; non esiste una pagina di storico completo.

## Relazioni in breve

```mermaid
erDiagram
    Utente ||--o| Dipendente : "ha"
    Dipendente }o--o| Team : "appartiene a"
    Team ||--|| Dipendente : "capogruppo"
    Dipendente ||--o{ Avviso : "destinatario capogruppo"
    Dipendente ||--o{ Notifica : "destinatario"
    Dipendente ||--o{ Patente : "possiede"
    Dipendente ||--o{ DipendenteRuolo : "abilitato a"
    Sito ||--o{ Barca : "ospita"
    Barca ||--o| GestioneBarca : "ha"
    GestioneBarca }o--o| Team : "gestita da"
    Barca ||--o{ AssegnazioneTeam : "ha"
    Team ||--o{ AssegnazioneTeam : "lavora in"
    AssegnazioneTeam ||--o{ AssegnazionePersona : "composta da"
    Dipendente ||--o{ AssegnazionePersona : "lavora come"
    Dipendente ||--o{ Assenza : "è assente"
    Utente o|--o{ Assenza : "decisore"
    Barca ||--o{ SlotNonLavorativo : "ha"
    Dipendente ||--o{ Richiesta : "è richiesto"
    Barca ||--o{ Richiesta : "slot richiesto"
    Team o|--o{ Richiesta : "riferimento operativo team richiedente"
    Utente ||--o{ Richiesta : "richiedente, destinatario o decisore"
    Richiesta o|--o| AssegnazionePersona : "accettata crea"
```

## Seed

Date relative a oggi. Contenuto coerente con il prototipo:

- **Utenti:** il supervisore Mario Rossi e un utente per ogni lavoratore, con email `nome.cognome@portplanner.it`. Password di prova uguale per tutti, `Prova123` (solo demo, scritta nel README con un account per profilo).
- **Lavoratori:** 25 (24 in cinque team, più Marta Pini senza team), nomi inventati e telefoni finti (`+39 000 000 01NN`), con i personaggi del prototipo (Anna Conti, Luca Moro, Giorgio Neri, Sara Fontana, Paolo Riva, Luigi Marini a chiamata, Marco Bruno, Marta Pini senza team, Davide Longo). Mix di contratti, ruoli multipli e patenti (valide, scadute, mancanti).
- **Team:** cinque, ognuno con capogruppo (Anna Conti nel Team 2).
- **Siti e barche:** Sito 1–4. Barca A (Sito 1, oggi + 3 giorni), Barca B (Sito 2, oggi + 4), Barca C (Sito 4, da oggi + 3 a oggi + 6), Barca D ed E dopo 7 giorni, Barca F (Sito 1, da oggi + 13 a oggi + 18, gestita dal Team 3) e Barca G (Sito 4, da oggi + 15 a oggi + 21) per la vista a 31 giorni, con turni senza anomalie. Sito 3 libero oggi. Il Team 2 gestisce la Barca A. Nessuno storico: il seed parte da oggi (D16).
- **Griglia di Barca A:** la griglia 4 giorni per 4 slot riproduce la tabella "Dati canonici" delle specifiche dettagliate: 7 assegnazioni (4 del supervisore, 3 scelte dal capogruppo del Team 2), 5 slot non lavorativi, gli altri da scegliere. Giorgio Neri lavora 12 ore di fila venerdì; Luigi Marini lavora mercoledì su A, venerdì su B e lunedì su C.
- **Anomalie di anagrafica:** una patente scaduta (Giorgio Neri, muletto), una in scadenza (Valentina Testa, gru), un contratto scaduto (Andrea Pellegrini), uno non ancora iniziato (Laura Basile), Luigi Marini a chiamata, Marta Pini senza team. La patente di Luigi Marini scade tra 45 giorni, così resta "valida" come nel prototipo.
- **Assegnazioni:** in tutto 33 slot assegnati con 102 persone, alcune imposte dal supervisore, alcune scelte dal capogruppo, 12 slot non lavorativi e quattro casi per le anomalie: ruolo senza patente (Carlo Fiore gruista senza patente, Giorgio Neri muletista con patente scaduta), riposo breve (Marco Bruno, 18–24 e poi 0–6), contratto scaduto assegnato (Andrea Pellegrini), persona senza team (Marta Pini) e persona di un altro team (Luca Moro nel Team 5).
- **Assenze:** ferie approvate di Anna Conti da oggi + 2 a oggi + 4 inclusi, un permesso in attesa, una malattia approvata e una ferie rifiutata. I giorni sono offset da oggi, non etichette fisse della settimana.
- **Disponibilità:** Luigi Marini (a chiamata) ha la settimana prossima con quattro giorni disponibili e, in più, la disponibilità accesa in ogni giorno in cui il seed gli assegna un turno, come nell'app (un turno assegnato rende il giorno disponibile). Così la demo non mostra l'avviso «disponibilità non dichiarata» sui suoi turni.

Il test sul seed verifica: un solo team per slot, nessuna persona in due siti nello stesso slot, ogni capogruppo è membro del suo team, barche senza sovrapposizioni sullo stesso sito.

## Come si divide il lavoro in Pull Request

Cinque PR in sequenza: la successiva parte da `main` dopo il merge della precedente.

1. `feat/dominio-anagrafica`: `Utente`, `Dipendente`, `DipendenteRuolo`, `Patente`, `Team` e i loro `enum`, `PortPlannerDbContext`, progetto `PortPlanner.Tests`. Il vecchio `User` del template resta finché il login non passa a `Utente` (PR 5, ora fatta: `User`, le sue query e gli utenti `email1@test.it` sono stati tolti).
2. `feat/dominio-pianificazione`: `Sito`, `Barca`, `GestioneBarca`, `AssegnazioneTeam`, `SlotNonLavorativo`, `AssegnazionePersona`, `Slot`, `TipoMerce`, `OrigineAssegnazione`.
3. `feat/seed`: `DataGenerator` con circa 25 lavoratori, 5 team, 4 siti e 5 barche; password di prova nel README.
4. `test/seed`: i test sul seed (un solo team per slot, nessuna persona in due siti nello stesso slot, ogni capogruppo è membro del suo team, barche senza sovrapposizioni sullo stesso sito).
5. `feat/login-profilo`: login agganciato a `Utente`, profilo nel claim (D15), test di login.

Fuori da queste PR: Avviso, Notifica, disponibilità e preferenze, servizio di validazione degli avvisi, schermate.
