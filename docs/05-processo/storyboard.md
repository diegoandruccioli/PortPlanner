# Storyboard dei flussi principali

I nomi, i team, le barche, i siti e le date sono dati di esempio inventati. Le schermate sono link ai mockup SVG del progetto; non sono incorporate immagini binarie. Non servono schizzi fotografati per queste scene.

## 1. Il supervisore assegna un team a una barca

### Scena 1 — Apre il dettaglio della barca

- **Attore:** supervisore.
- **Obiettivo:** assegnare un team alla gestione di Barca A per il periodo pianificato.
- **Schermata:** [Maschera 3.0 senza team](../03-mockup/svg/19-maschera-3-0-senza-team-1440x900.svg).
- **Azione dell'utente:** dalla home apre il dettaglio di Barca A e controlla il selettore «Team che gestisce la barca».
- **Esito:** la barca non ha ancora un team; gli slot restano disattivati e la schermata invita ad assegnarne uno.

### Scena 2 — Sceglie il team gestore

- **Attore:** supervisore.
- **Obiettivo:** affidare la gestione della barca a Team 2.
- **Schermata:** [Selezione del team gestore](../03-mockup/svg/90-maschera-3-0-scegli-team-gestore-1440x900.svg).
- **Azione dell'utente:** apre il selettore e sceglie Team 2.
- **Esito:** essendo la prima assegnazione, il team viene assegnato subito, senza conferma; il capogruppo può pianificare gli slot lavorabili.

## 2. Il capogruppo chiede una persona a un altro team

### Scena 3 — Seleziona la persona da richiedere

- **Attore:** capogruppo di Team 4.
- **Obiettivo:** chiedere una persona di Team 2 per coprire uno slot.
- **Schermata:** [Richiesta di dipendenti da altri team](../03-mockup/svg/67-capogruppo-pagina-2-1-richiedi-dipendenti-1440x900.svg).
- **Azione dell'utente:** nella pagina dello slot apre «Richiedi dipendenti da altri team», sceglie ruolo e persona e preme «Richiedi».
- **Esito:** la richiesta viene inviata al capogruppo della persona; la riga passa allo stato «Inviata».

### Scena 4 — Verifica dell'invio

- **Attore:** capogruppo di Team 4.
- **Obiettivo:** verificare che la richiesta sia stata inoltrata.
- **Schermata:** [Richiesta inviata](../03-mockup/svg/156-capogruppo-pagina-2-1-richiesta-inviata-toast-1440x900.svg).
- **Azione dell'utente:** legge il toast di conferma; può annullare la richiesta dal toast.
- **Esito:** il capogruppo di Team 2 riceve la richiesta, che resta in attesa di una decisione.

### Scena 5 — Il capogruppo ricevente valuta la richiesta

- **Attore:** capogruppo di Team 2.
- **Obiettivo:** decidere se concedere la persona per lo slot indicato.
- **Schermata:** [Richieste ricevute in attesa](../03-mockup/svg/71-capogruppo-richieste-in-attesa-1440x900.svg).
- **Azione dell'utente:** apre «Richieste», controlla richiedente, slot e possibili sovrapposizioni, quindi sceglie «Accetta».
- **Esito:** la persona viene assegnata al team richiedente per quello slot.

### Scena 6 — Conferma dell'accettazione

- **Attore:** capogruppo di Team 2.
- **Obiettivo:** controllare l'esito della decisione.
- **Schermata:** [Richiesta accettata](../03-mockup/svg/72-capogruppo-richieste-accettata-toast-1440x900.svg).
- **Azione dell'utente:** legge il toast che conferma il lavoro della persona per Team 4.
- **Esito:** la richiesta risulta accettata e la persona lavora per il team richiedente nel solo slot indicato.

## 3. Il dipendente consulta i turni dal telefono

### Scena 7 — Controlla i turni

- **Attore:** dipendente con contratto.
- **Obiettivo:** sapere quando e dove lavorerà.
- **Schermata:** [Turni del dipendente](../03-mockup/svg/82-dipendente-contratto-turni-390x844.svg).
- **Azione dell'utente:** apre «Turni» e legge la card di oggi e l'elenco dei prossimi turni.
- **Esito:** conosce slot, barca, sito e team assegnati. La schermata è informativa: non deve confermare né rifiutare i turni.

## 4. Il dipendente chiede un'assenza dal telefono

### Scena 8 — Apre la richiesta di assenza

- **Attore:** dipendente con contratto.
- **Obiettivo:** avviare una richiesta di ferie o permesso.
- **Schermata:** [Le mie assenze](../03-mockup/svg/127-dipendente-contratto-assenze-390x844.svg).
- **Azione dell'utente:** dal profilo apre «Le mie assenze» e tocca «Richiedi assenza».
- **Esito:** si apre il modulo per inserire tipo e periodo.

### Scena 9 — Compila e invia il modulo

- **Attore:** dipendente con contratto.
- **Obiettivo:** chiedere un permesso per un periodo inventato.
- **Schermata:** [Modulo di richiesta assenza](../03-mockup/svg/128-dipendente-contratto-richiedi-assenza-390x844.svg).
- **Azione dell'utente:** seleziona «Permesso», inserisce le date e un motivo facoltativo, poi tocca «Invia richiesta». Se sono presenti turni nel periodo, legge l'avviso: l'invio resta consentito.
- **Esito:** la richiesta viene inoltrata al supervisore per la decisione; gli eventuali turni diventano da coprire se l'assenza viene approvata.

### Scena 10 — Controlla lo stato della richiesta

- **Attore:** dipendente con contratto.
- **Obiettivo:** verificare che l'invio sia riuscito.
- **Schermata:** [Richiesta di assenza inviata](../03-mockup/svg/129-dipendente-contratto-richiesta-inviata-toast-390x844.svg).
- **Azione dell'utente:** legge il toast e controlla che la richiesta compaia nell'elenco come «In attesa».
- **Esito:** la richiesta è registrata e il supervisore deve ancora approvarla o rifiutarla.
