declare var bootstrap: any;

// La finestra "Gestione barca" della Home: scelta degli slot (capogruppo) e cambio del team o blocco dei giorni (supervisore).
// I comandi passano da PortPlanner.azioni (pp-azioni.ts); qui resta solo l'anteprima, che non cambia nulla sul server.
(() => {
    // Risposta di Scegli, Modifica e dell'anteprima: i campi presenti dipendono dall'azione.
    interface Esito {
        aggiunto: boolean;
        team: string;
        nuovoTeam: string;
        barca: string;
        gettone: string;
        conferma: boolean;
        persone: number;
        pendenti: number;
        accettate: number;
        imposti: number;
        giorniBloccati: number;
        avvisati: number;
        slotTolti: number[];
    }

    const pagina = document.getElementById("gestioneBarca")!;
    const modal = bootstrap.Modal.getOrCreateInstance(pagina);
    const azioni = PortPlanner.azioni<Esito>(pagina, "gestione-barca:" + location.pathname + ":" + pagina.dataset["barca"], 6000);
    const selettore = <HTMLSelectElement | null>pagina.querySelector("[data-team-gestore]");
    let inCorso = false;
    let confermaAperta = false;

    pagina.addEventListener("hidden.bs.modal", () => {
        if (!confermaAperta)
            location.assign(pagina.dataset["urlHome"]!);
    });
    modal.show();
    azioni.mostraSalvato("Annulla", () => "Operazione annullata.");

    if (!selettore) {
        pagina.addEventListener("click", async evento => {
            const pulsante = <HTMLElement | null>(<HTMLElement>evento.target).closest("[data-scelta-barca]");
            if (!pulsante || inCorso)
                return;

            inCorso = true;
            const dati = pulsante.dataset;
            await azioni.esegui("Scegli", {
                barcaId: pagina.dataset["barca"], versione: pagina.dataset["versione"],
                data: dati["giorno"], slot: Number(dati["slot"])
            }, esito => dati["etichetta"] + (esito.aggiunto ? " aggiunto ai turni del " : " rimosso dai turni del ") + esito.team,
            esito => esito.gettone);
            inCorso = false;
        });
        return;
    }

    const teamAttuale = selettore.value;

    async function anteprima(comando: any): Promise<Esito> {
        const risposta = await fetch(pagina.dataset["urlAnteprima"]!, {
            method: "POST",
            credentials: "same-origin",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(comando)
        });
        if (!risposta.ok) {
            const problema = await risposta.json().catch(() => null);
            throw new Error(problema?.errore ?? "Operazione non riuscita: ricarica la pagina.");
        }
        return await risposta.json();
    }

    async function modifica(azione: number, dati: any, etichetta: string, controllo: HTMLElement) {
        if (inCorso)
            return;

        inCorso = true;
        const comando: any = { barcaId: pagina.dataset["barca"], versione: pagina.dataset["versione"], azione, ...dati };
        try {
            const esito = await anteprima(comando);
            if (esito.conferma) {
                const richieste = `${esito.persone} persone coinvolte; ${esito.pendenti} richieste in attesa annullate e ${esito.accettate} accettate conservate e scollegate.`;
                const riepilogo: PortPlanner.Conferma = azione === 0
                    ? {
                        titolo: `Cambiare il team che gestisce ${esito.barca}?`,
                        righe: [
                            `Da ${esito.team} → a ${esito.nuovoTeam}.`,
                            `${esito.slotTolti.length} slot da rimuovere dalle scelte del vecchio capogruppo.`,
                            richieste,
                            `${esito.imposti} slot imposti dal supervisore e ${esito.giorniBloccati} giorni interamente non lavorativi restano invariati. Tutti i blocchi della barca restano.`,
                            `Capigruppo avvisati: ${esito.avvisati}.`
                        ],
                        pulsante: "Cambia team"
                    }
                    : {
                        titolo: `Segnare ${etichetta} come non lavorativo?`,
                        righe: [
                            "Fasce scelte da rimuovere: " + esito.slotTolti.map(slot => `${slot * 6} – ${slot * 6 + 6}`).join(", ") + ".",
                            richieste,
                            `${esito.imposti} slot imposti restano. Capigruppo avvisati: ${esito.avvisati}.`
                        ],
                        pulsante: "Blocca comunque",
                        distruttiva: true
                    };

                confermaAperta = true;
                modal.hide();
                comando.confermato = await azioni.chiedi(riepilogo);
                modal.show();
                confermaAperta = false;
                controllo.focus();
                if (!comando.confermato)
                    return;
            }

            await azioni.esegui("Modifica", comando, risultato => {
                const testo = azione === 0 ? `${risultato.barca} ora gestita dal ${risultato.team}`
                    : `${etichetta} · ${azione === 1 ? "segnato come non lavorativo" : "ripristinato"}`;
                return risultato.avvisati ? `${testo} · ${risultato.avvisati} ${risultato.avvisati === 1 ? "capogruppo avvisato" : "capigruppo avvisati"}` : testo;
            }, risultato => risultato.gettone);
        } catch (errore) {
            azioni.mostraErrore(errore.message);
        } finally {
            selettore!.value = teamAttuale;
            inCorso = false;
        }
    }

    selettore.addEventListener("change", () => modifica(0, { nuovoTeamId: selettore.value }, "", selettore));
    pagina.addEventListener("click", evento => {
        const pulsante = <HTMLElement | null>(<HTMLElement>evento.target).closest("[data-azione-barca]");
        if (!pulsante)
            return;

        const dati = pulsante.dataset;
        modifica(Number(dati["azioneBarca"]),
            { data: dati["giorno"], slot: dati["slot"] === undefined ? null : Number(dati["slot"]) },
            dati["etichetta"]!, pulsante);
    });
})();
