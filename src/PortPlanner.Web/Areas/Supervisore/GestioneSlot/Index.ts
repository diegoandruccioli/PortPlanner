declare var bootstrap: any;

// Pagina 2.1: aggiungere, sostituire e togliere le persone di un turno.
// Dopo ogni azione la pagina si ricarica e il toast con "Annulla" viene mostrato dopo il caricamento.
namespace Supervisore.GestioneSlot {

    interface Esito {
        entrato: string;
        uscito: any;
        richiestaIds: string[];
        nomeEntrato: string;
        nomeUscito: string;
        anomaliaDiRuolo: string;
        avvisi: string[];
    }

    // Quello che serve al toast dopo il ricaricamento.
    interface Avviso {
        testo: string;
        errore?: boolean;
        annulla?: any;
    }

    const chiaveAvviso = "pp-gestione-slot";

    const pagina = document.getElementById("gestioneSlot");
    const pannello = document.getElementById("candidati");
    const elenco = <HTMLElement>pannello.querySelector("[data-elenco]");
    const cerca = <HTMLInputElement>document.getElementById("cercaCandidato");
    const ruolo = <HTMLSelectElement>document.getElementById("ruoloCandidato");

    // Chi si sta sostituendo, vuoto se si sta aggiungendo.
    let esce: string = null;
    // Vero se il pannello è stato aperto per cercare in altri team.
    let altriPrima = false;

    function comando(): any {
        return {
            barcaId: pagina.dataset.barcaId,
            data: pagina.dataset.data,
            slot: Number(pagina.dataset.slot),
            teamAttualeId: pagina.dataset.teamId
        };
    }

    async function invia(azione: string, corpo: any): Promise<Esito> {
        const gettone = <HTMLInputElement>pagina.querySelector("input[name=__RequestVerificationToken]");
        const risposta = await fetch(pagina.dataset["url" + azione], {
            method: "POST",
            credentials: "same-origin",
            headers: {
                "Content-Type": "application/json",
                "Accept": "application/json",
                "X-Requested-With": "XMLHttpRequest",
                "RequestVerificationToken": gettone.value
            },
            body: JSON.stringify(corpo)
        });

        if (!risposta.ok) {
            const problema = await risposta.json().catch(() => null);
            throw new Error(problema?.errore ?? "Operazione non riuscita: ricarica la pagina.");
        }

        return await risposta.json();
    }

    function ricaricaCon(avviso: Avviso) {
        sessionStorage.setItem(chiaveAvviso, JSON.stringify(avviso));
        location.reload();
    }

    // Esegue il comando e prepara il toast; "Annulla" fa l'operazione inversa.
    async function esegui(azione: string, corpo: any, testo: (e: Esito) => string) {
        try {
            const esito = await invia(azione, corpo);

            ricaricaCon({
                testo: testo(esito),
                annulla: { ...comando(), entrato: esito.entrato, uscito: esito.uscito, richiestaIds: esito.richiestaIds }
            });
        } catch (errore) {
            ricaricaCon({ testo: errore.message, errore: true });
        }
    }

    // Patente mancante e avvisi contrattuali non bloccano: si dicono nel messaggio.
    function dettagli(esito: Esito): string {
        const parti: string[] = [];
        if (esito.anomaliaDiRuolo)
            parti.push(esito.anomaliaDiRuolo.toLowerCase());
        if (esito.avvisi.length > 0)
            parti.push(esito.avvisi.length === 1 ? "con 1 avviso" : `con ${esito.avvisi.length} avvisi`);

        return parti.map(p => ` · ${p}`).join("");
    }

    function filtra() {
        const testo = cerca.value.trim().toLowerCase();
        elenco.querySelectorAll<HTMLElement>("[data-candidato]").forEach(voce => {
            voce.hidden = !voce.dataset.nome.toLowerCase().includes(testo);
        });
    }

    async function carica() {
        const parametri = new URLSearchParams({
            barcaId: pagina.dataset.barcaId,
            data: pagina.dataset.data,
            slot: pagina.dataset.slot,
            ruolo: ruolo.value,
            sostituzione: String(!!esce),
            altriPrima: String(altriPrima)
        });
        elenco.textContent = "Caricamento…";

        const risposta = await fetch(`${pagina.dataset.urlCandidati}?${parametri}`, { credentials: "same-origin" });
        if (!risposta.ok) {
            elenco.textContent = "Non è stato possibile leggere i candidati: ricarica la pagina.";
            return;
        }

        // HTML scritto dal nostro server con Razor, che codifica i testi.
        elenco.innerHTML = await risposta.text();
        filtra();
    }

    // Lo stesso pannello serve per aggiungere, sostituire e cercare in altri team: cambiano titolo e ordine.
    function apri(ruoloScelto: string, titolo: string, sostituito: string, daAltri = false) {
        esce = sostituito;
        altriPrima = daAltri;
        ruolo.value = ruoloScelto;
        cerca.value = "";
        // Chi entra al posto di un altro ne prende il ruolo, quindi non si sceglie.
        (<HTMLElement>pannello.querySelector("[data-filtro-ruolo]")).hidden = !!sostituito;
        document.getElementById("titoloCandidati").textContent = titolo;

        bootstrap.Offcanvas.getOrCreateInstance(pannello).show();
        carica();
    }

    // Chi è assente si può inserire lo stesso, dopo una conferma. Il pannello si chiude per far posto alla finestra.
    async function scegli(id: string, nome: string, assenza: string) {
        if (assenza) {
            const offcanvas = bootstrap.Offcanvas.getOrCreateInstance(pannello);
            offcanvas.hide();
            const si = await conferma(`Inserire ${nome} anche se è assente?`,
                `${nome} è ${assenza}. Il turno resta con l'avviso di assenza.`, "Inserisci comunque");
            if (!si) {
                offcanvas.show();
                carica();
                return;
            }
        }

        if (esce)
            await esegui("Sostituisci", { ...comando(), esceId: esce, entraId: id },
                e => `Al posto di ${e.nomeUscito} ora c'è ${e.nomeEntrato}${dettagli(e)}`);
        else
            await esegui("Aggiungi", { ...comando(), dipendenteId: id, ruolo: Number(ruolo.value) },
                e => `${nome} ora è nel turno${dettagli(e)}`);
    }

    function conferma(titolo: string, testo: string, pulsante: string): Promise<boolean> {
        const finestra = document.getElementById("conferma");
        finestra.querySelector(".modal-title").textContent = titolo;
        finestra.querySelector(".modal-body").textContent = testo;

        const si = <HTMLButtonElement>finestra.querySelector("[data-conferma]");
        si.textContent = pulsante;
        const modale = bootstrap.Modal.getOrCreateInstance(finestra);
        return new Promise(risolvi => {
            let risposta = false;
            si.onclick = () => { risposta = true; modale.hide(); };
            finestra.addEventListener("hidden.bs.modal", () => risolvi(risposta), { once: true });
            modale.show();
        });
    }

    async function rimuovi(id: string, nome: string) {
        if (await conferma(`Rimuovere ${nome} dallo slot?`, `${nome} non lavorerà più in questo turno.`, "Rimuovi"))
            await esegui("Rimuovi", { ...comando(), dipendenteId: id }, () => `${nome} non è più nel turno`);
    }

    async function annulla(corpo: any) {
        try {
            await invia("Annulla", corpo);
            ricaricaCon({ testo: "Operazione annullata" });
        } catch (errore) {
            ricaricaCon({ testo: errore.message, errore: true });
        }
    }

    function mostra(avviso: Avviso) {
        const toast = document.getElementById("avviso");
        toast.classList.toggle("text-bg-success", !avviso.errore);
        toast.classList.toggle("text-bg-danger", !!avviso.errore);
        toast.querySelector("[data-icona]").className = avviso.errore ? "fa-solid fa-circle-exclamation me-2" : "fa-solid fa-check me-2";
        toast.querySelector("[data-testo]").textContent = avviso.testo;

        const pulsante = <HTMLButtonElement>toast.querySelector("[data-annulla]");
        pulsante.hidden = !avviso.annulla;
        pulsante.onclick = () => annulla(avviso.annulla);

        bootstrap.Toast.getOrCreateInstance(toast, { delay: 6000 }).show();
    }

    pagina.addEventListener("click", evento => {
        const pulsante = <HTMLButtonElement>(<HTMLElement>evento.target).closest("button");
        if (!pulsante)
            return;

        const dati = pulsante.dataset;
        if (dati.aggiungi)
            apri(dati.aggiungi, "Aggiungi al turno", null);
        else if (dati.altri)
            // Il supervisore non crea una richiesta: la persona entra subito.
            apri("0", "Richiedi dipendenti da altri team", null, true);
        else if (dati.sostituisci)
            apri(dati.ruolo, `Sostituisci ${dati.nome}`, dati.sostituisci);
        else if (dati.rimuovi)
            rimuovi(dati.rimuovi, dati.nome);
        else if (dati.scegli) {
            // Un secondo clic mentre il comando è in corso non deve ripeterlo.
            pulsante.disabled = true;
            scegli(dati.scegli, dati.scelto, dati.assenza);
        }
    });

    cerca.addEventListener("input", filtra);
    ruolo.addEventListener("change", carica);

    const salvato = sessionStorage.getItem(chiaveAvviso);
    if (salvato) {
        sessionStorage.removeItem(chiaveAvviso);
        mostra(JSON.parse(salvato));
    }
}
