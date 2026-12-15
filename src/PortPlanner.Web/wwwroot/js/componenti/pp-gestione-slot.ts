declare var bootstrap: any;

// Pagina 2.1: aggiungere, sostituire e togliere le persone di un turno. La view deve avere l'elemento
// #gestioneSlot, il pannello #candidati e la parziale _ConfermaEAvviso.
// Dopo ogni azione la pagina si ricarica e il toast con "Annulla" viene mostrato dopo il caricamento.
namespace PortPlanner.GestioneSlot {

    interface Esito {
        entrato: string;
        uscito: any;
        richiestaIds: string[];
        avvisiIds: string[];
        notificaIds: string[];
        capigruppoAvvisati: string[];
        nomeEntrato: string;
        nomeUscito: string;
        anomaliaDiRuolo: string;
        avvisi: string[];
        // Presente per il capogruppo: i dati per annullare restano sul server.
        gettone?: string;
        // Solo per "Richiedi": vuoti se la richiesta va al supervisore.
        capogruppoDestinatario?: string;
        teamDestinatario?: string;
    }

    const pagina = document.getElementById("gestioneSlot")!;
    const azioni = PortPlanner.azioni<Esito>(pagina, "pp-gestione-slot", 6000);
    const pannello = document.getElementById("candidati")!;
    const elenco = <HTMLElement>pannello.querySelector("[data-elenco]");
    const cerca = <HTMLInputElement>document.getElementById("cercaCandidato");
    const ruolo = <HTMLSelectElement>document.getElementById("ruoloCandidato");

    // Chi si sta sostituendo, vuoto se si sta aggiungendo.
    let esce: string | null = null;
    // Vero se il pannello è stato aperto per cercare in altri team.
    let altriTeam = false;

    function comando(): any {
        return {
            barcaId: pagina.dataset.barcaId,
            data: pagina.dataset.data,
            slot: Number(pagina.dataset.slot),
            teamAttualeId: pagina.dataset.teamId
        };
    }

    // Esegue il comando e prepara il toast; "Annulla" fa l'operazione inversa.
    async function esegui(azione: string, corpo: any, testo: (e: Esito) => string) {
        await azioni.esegui(azione, corpo, testo,
            esito => esito.gettone
                ? { gettone: esito.gettone }
                : {
                    ...comando(), entrato: esito.entrato, uscito: esito.uscito,
                    richiestaIds: esito.richiestaIds, avvisiIds: esito.avvisiIds, notificaIds: esito.notificaIds
                });
    }

    // Patente mancante, avvisi contrattuali e capigruppo avvisati non bloccano: si dicono nel messaggio.
    function dettagli(esito: Esito): string {
        const parti: string[] = [];
        if (esito.anomaliaDiRuolo)
            parti.push(esito.anomaliaDiRuolo.toLowerCase());
        if (esito.avvisi.length > 0)
            parti.push(esito.avvisi.length === 1 ? "con 1 avviso" : `con ${esito.avvisi.length} avvisi`);

        if (esito.capigruppoAvvisati.length > 0)
            parti.push(`${esito.capigruppoAvvisati.join(" e ")} ${esito.capigruppoAvvisati.length === 1 ? "avvisato" : "avvisati"}`);

        return parti.map(p => ` · ${p}`).join("");
    }

    function filtra() {
        const testo = cerca.value.trim().toLowerCase();
        elenco.querySelectorAll<HTMLElement>("[data-candidato]").forEach(voce => {
            voce.hidden = !voce.dataset.nome!.toLowerCase().includes(testo);
        });
    }

    // La lettura in corso: una nuova annulla la precedente, così una risposta in ritardo non sostituisce
    // l'elenco del ruolo scelto dopo.
    let lettura: AbortController | null = null;

    async function carica() {
        const parametri = new URLSearchParams({
            barcaId: pagina.dataset.barcaId!,
            data: pagina.dataset.data!,
            slot: pagina.dataset.slot!,
            ruolo: ruolo.value,
            sostituzione: String(!!esce),
            altriTeam: String(altriTeam)
        });
        elenco.textContent = "Caricamento…";

        lettura?.abort();
        const questa = lettura = new AbortController();
        try {
            // Con questa intestazione, a sessione scaduta il server risponde 401 e non con la pagina di accesso.
            const risposta = await fetch(`${pagina.dataset.urlCandidati}?${parametri}`, {
                credentials: "same-origin",
                headers: { "X-Requested-With": "XMLHttpRequest" },
                signal: questa.signal
            });
            if (!risposta.ok)
                throw new Error(`${risposta.status}`);

            const html = await risposta.text();
            if (questa.signal.aborted)
                return;

            // HTML scritto dal nostro server con Razor, che codifica i testi.
            elenco.innerHTML = html;
            filtra();
        } catch {
            if (!questa.signal.aborted)
                elenco.textContent = "Non è stato possibile leggere i candidati: ricarica la pagina.";
        }
    }

    // Lo stesso pannello serve per aggiungere, sostituire e cercare in altri team: cambiano titolo e ordine.
    function apri(ruoloScelto: string, titolo: string, sostituito: string | null, daAltri = false) {
        esce = sostituito;
        altriTeam = daAltri;
        ruolo.value = ruoloScelto;
        cerca.value = "";
        // Chi entra al posto di un altro ne prende il ruolo, quindi non si sceglie.
        (<HTMLElement>pannello.querySelector("[data-filtro-ruolo]")).hidden = !!sostituito;
        document.getElementById("titoloCandidati")!.textContent = titolo;

        bootstrap.Offcanvas.getOrCreateInstance(pannello).show();
        carica();
    }

    // Chi è assente o fuori competenza si inserisce solo dopo una conferma. Il pannello si chiude per far posto
    // alla finestra.
    async function scegli(id: string, nome: string, motivo: string | undefined) {
        // Il capogruppo non fa entrare chi è di un altro team: lo richiede.
        const richiede = altriTeam && !!pagina.dataset.urlRichiedi;
        if (motivo) {
            const offcanvas = bootstrap.Offcanvas.getOrCreateInstance(pannello);
            offcanvas.hide();
            const si = await azioni.chiedi({
                titolo: richiede ? `Richiedere comunque ${nome}?` : `Inserire comunque ${nome}?`,
                righe: [richiede ? motivo : `${motivo} Il turno resta con l'avviso.`],
                pulsante: richiede ? "Richiedi comunque" : "Inserisci comunque"
            });
            if (!si) {
                offcanvas.show();
                carica();
                return;
            }
        }

        if (richiede)
            await esegui("Richiedi", { ...comando(), dipendenteId: id, ruolo: Number(ruolo.value) },
                e => e.teamDestinatario
                    ? `Richiesta inviata al capogruppo del ${e.teamDestinatario} (${e.capogruppoDestinatario})`
                    : "Richiesta inviata al supervisore");
        else if (esce)
            await esegui("Sostituisci", { ...comando(), esceId: esce, entraId: id },
                e => `Al posto di ${e.nomeUscito} ora c'è ${e.nomeEntrato}${dettagli(e)}`);
        else
            await esegui("Aggiungi", { ...comando(), dipendenteId: id, ruolo: Number(ruolo.value) },
                e => `${nome} ora è nel turno${dettagli(e)}`);
    }

    async function rimuovi(id: string, nome: string) {
        const si = await azioni.chiedi({
            titolo: `Rimuovere ${nome} dallo slot?`,
            righe: [`${nome} non lavorerà più in questo turno.`],
            pulsante: "Rimuovi"
        });
        if (si)
            await esegui("Rimuovi", { ...comando(), dipendenteId: id }, () => `${nome} non è più nel turno`);
    }

    pagina.addEventListener("click", evento => {
        const pulsante = <HTMLButtonElement>(<HTMLElement>evento.target).closest("button");
        if (!pulsante)
            return;

        const dati = pulsante.dataset;
        if (dati.aggiungi)
            apri(dati.aggiungi, "Aggiungi al turno", null);
        else if (dati.altri)
            // Per il supervisore la persona entra subito, per il capogruppo parte una richiesta.
            apri("0", "Richiedi dipendenti da altri team", null, true);
        else if (dati.sostituisci)
            apri(dati.ruolo!, `Sostituisci ${dati.nome}`, dati.sostituisci);
        else if (dati.rimuovi)
            rimuovi(dati.rimuovi, dati.nome!);
        else if (dati.scegli) {
            // Un secondo clic mentre il comando è in corso non deve ripeterlo.
            pulsante.disabled = true;
            scegli(dati.scegli, dati.scelto!, dati.motivo);
        }
    });

    cerca.addEventListener("input", filtra);
    ruolo.addEventListener("change", carica);

    azioni.mostraSalvato("Annulla", () => "Operazione annullata");

}
