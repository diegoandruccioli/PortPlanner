(() => {
    const pagina = document.querySelector<HTMLElement>(".assenze-pagina");
    if (!pagina)
        return;

    const azioni = PortPlanner.azioni<any>(pagina, "assenze", 10000);
    azioni.mostraSalvato("Annulla", () => "Decisione annullata.");

    const finestraMalattia = document.getElementById("registraMalattia")!;
    const modaleMalattia = (window as any).bootstrap.Modal.getOrCreateInstance(finestraMalattia);
    const dipendenteMalattia = finestraMalattia.querySelector<HTMLSelectElement>("#dipendenteMalattia")!;
    const dalMalattia = finestraMalattia.querySelector<HTMLInputElement>("#dalMalattia")!;
    const alMalattia = finestraMalattia.querySelector<HTMLInputElement>("#alMalattia")!;
    const motivoMalattia = finestraMalattia.querySelector<HTMLTextAreaElement>("#motivoMalattia")!;
    const registraMalattia = finestraMalattia.querySelector<HTMLButtonElement>("[data-registra-malattia]")!;

    const finestraRifiuto = document.getElementById("rifiutaRichiesta")!;
    const modaleRifiuto = (window as any).bootstrap.Modal.getOrCreateInstance(finestraRifiuto);
    const motivoRifiuto = finestraRifiuto.querySelector<HTMLTextAreaElement>("#motivoRifiuto")!;
    const confermaRifiuto = finestraRifiuto.querySelector<HTMLButtonElement>("[data-conferma-rifiuto]")!;
    let assenzaDaRifiutare: string | null = null;

    async function approva(bottone: HTMLButtonElement, assenzaId: string) {
        try {
            const url = new URL(pagina!.dataset.urlTurniCoinvolti!, location.href);
            url.searchParams.set("assenzaId", assenzaId);
            const risposta = await fetch(url.toString(), {
                credentials: "same-origin",
                headers: { "Accept": "application/json" }
            });
            if (!risposta.ok) {
                const problema = await risposta.json().catch(() => null);
                throw new Error(problema?.errore ?? "Non è stato possibile caricare i turni coinvolti.");
            }

            const dati: { turni: Array<{ descrizione: string }> } = await risposta.json();
            const card = bottone.closest<HTMLElement>(".card-richiesta-assenza")!;
            const nome = card.querySelector("strong")?.textContent?.trim() ?? "il dipendente";
            const periodo = card.querySelector(".badge-stato-assenza")?.textContent?.trim() ?? "";
            const righe = ["Periodo: " + periodo];
            righe.push(...(dati.turni.length
                ? dati.turni.map(turno => turno.descrizione)
                : ["Nessun turno coinvolto."]));
            const riquadro = card.querySelector<HTMLElement>(".riquadro-capogruppo-assente");
            if (riquadro)
                righe.push(riquadro.textContent.trim());

            if (!await azioni.chiedi({
                titolo: "Approvare la richiesta di " + nome + "?",
                righe,
                pulsante: "Approva"
            }))
                return;

            await azioni.esegui("Approva", { assenzaId }, () => "Richiesta approvata.", esito => ({
                assenzaId: esito.assenzaId,
                statoPrima: esito.statoPrima,
                statoDopo: esito.statoDopo
            }));
        } catch (errore) {
            azioni.mostraErrore(errore instanceof Error ? errore.message : "Operazione non riuscita.");
        }
    }

    pagina.addEventListener("click", async evento => {
        if (!(evento.target instanceof Element))
            return;
        const bottone = evento.target.closest<HTMLButtonElement>("[data-azione]");
        if (!bottone || !pagina.contains(bottone))
            return;

        if (bottone.dataset.azione === "apri-malattia") {
            dipendenteMalattia.value = "";
            motivoMalattia.value = "";
            modaleMalattia.show();
            return;
        }

        const assenzaId = bottone.dataset.assenzaId;
        if (!assenzaId) {
            azioni.mostraErrore("La richiesta non è più disponibile. Ricarica la pagina.");
            return;
        }

        if (bottone.dataset.azione === "approva") {
            await approva(bottone, assenzaId);
        } else if (bottone.dataset.azione === "rifiuta") {
            assenzaDaRifiutare = assenzaId;
            motivoRifiuto.value = "";
            modaleRifiuto.show();
        }
    });

    confermaRifiuto.addEventListener("click", async () => {
        if (!assenzaDaRifiutare)
            return;
        const assenzaId = assenzaDaRifiutare;
        assenzaDaRifiutare = null;
        modaleRifiuto.hide();
        await azioni.esegui("Rifiuta", { assenzaId, motivo: motivoRifiuto.value },
            () => "Richiesta rifiutata.", esito => ({
                assenzaId: esito.assenzaId,
                statoPrima: esito.statoPrima,
                statoDopo: esito.statoDopo
            }));
    });

    registraMalattia.addEventListener("click", async () => {
        const dipendenteId = dipendenteMalattia.value;
        const dal = dalMalattia.value;
        const al = alMalattia.value;
        if (!dipendenteId) {
            azioni.mostraErrore("Seleziona un dipendente.");
            return;
        }
        if (!dal || !al || dal > al) {
            azioni.mostraErrore("La data finale non può precedere quella iniziale.");
            return;
        }

        modaleMalattia.hide();
        await azioni.esegui("Malattia", {
            dipendenteId,
            dal,
            al,
            motivo: motivoMalattia.value
        }, () => "Malattia registrata.", () => undefined);
    });
})();
