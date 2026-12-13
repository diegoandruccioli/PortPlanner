(() => {
    const datiToast = document.getElementById("teamUndoToastData");
    const formUndo = document.querySelector<HTMLFormElement>("#teamUndoForm");
    const scadenza = Number(datiToast?.dataset.residua) - 500;
    const residua = scadenza - performance.now();
    const durata = Number(datiToast?.dataset.durata) || 6000;
    const azioni = PortPlanner.azioni(document.body, "team", residua > 0 ? Math.min(residua, durata) : durata);
    if (datiToast && formUndo) {
        azioni.mostraAnnullabile(datiToast.dataset.message!, residua > 0 ? () => {
            if (performance.now() >= scadenza) {
                document.querySelector<HTMLButtonElement>("#avviso [data-annulla]")!.hidden = true;
                return;
            }
            formUndo.querySelector<HTMLInputElement>("[name=token]")!.value = datiToast.dataset.token!;
            formUndo.requestSubmit();
        } : undefined);
    }

    const formModifica = document.querySelector<HTMLFormElement>("#modificaTeamModal form");
    const capogruppoModifica = document.querySelector<HTMLSelectElement>("#capogruppoModifica");
    if (formModifica && capogruppoModifica) {
        const nomeCapogruppo = (opzione: HTMLOptionElement) => opzione.textContent.split(" · ")[0];
        const finestraModifica = formModifica.closest<HTMLElement>(".modal")!;
        const modaleModifica = (window as any).bootstrap.Modal.getOrCreateInstance(finestraModifica);
        let confermato = false;
        formModifica.addEventListener("submit", async evento => {
            const attuale = Array.from(capogruppoModifica.options).find(o => o.defaultSelected);
            const scelto = capogruppoModifica.selectedOptions[0];
            if (confermato || !attuale || !scelto || scelto === attuale)
                return;
            evento.preventDefault();
            const nomeTeam = formModifica.querySelector<HTMLInputElement>("[name=nome]")!.defaultValue;
            await new Promise<void>(risolvi => {
                finestraModifica.addEventListener("hidden.bs.modal", () => risolvi(), { once: true });
                modaleModifica.hide();
            });
            const ok = await azioni.chiedi({
                titolo: "Cambiare il capogruppo di " + nomeTeam + "?",
                righe: ["Il capogruppo di " + nomeTeam + " passa da " + nomeCapogruppo(attuale)
                    + " a " + nomeCapogruppo(scelto) + "."],
                pulsante: "Cambia capogruppo"
            });
            if (!ok) {
                modaleModifica.show();
                return;
            }
            confermato = true;
            formModifica.requestSubmit();
        });
    }

    const gestione = document.getElementById("gestioneMembri");
    if (!gestione)
        return;

    const squadra = new Map(Array.from(gestione.querySelectorAll<HTMLElement>("div[data-team]"),
        elemento => [elemento.dataset.team!, elemento.dataset] as [string, DOMStringMap]));
    const persone = Array.from(gestione.querySelectorAll<HTMLTemplateElement>("template[data-persona]"));
    const teamSelezionato = gestione.dataset.teamSelezionato;
    const form = gestione.querySelector<HTMLFormElement>("#appartenenzaTeam")!;
    const finestra = gestione.querySelector<HTMLElement>("#sceltaMembroTeam")!;
    const modale = (window as any).bootstrap.Modal.getOrCreateInstance(finestra);
    const elenco = finestra.querySelector<HTMLElement>("[data-opzioni-membri]")!;
    const continua = finestra.querySelector<HTMLButtonElement>("[data-continua-membri]")!;

    interface Opzione {
        valore: string;
        contenuto: Node;
        gruppo?: string;
    }

    function scegli(titolo: string, opzioni: Opzione[], conferma = "Continua",
        istruzioni = ""): Promise<string | null> {
        finestra.querySelector(".modal-title")!.textContent = titolo;
        finestra.querySelector("[data-istruzioni-membri]")!.textContent = istruzioni;
        continua.textContent = conferma;
        continua.disabled = true;

        return new Promise(risolvi => {
            let scelta: string | null = null;
            elenco.replaceChildren();
            for (const opzione of opzioni) {
                const etichetta = document.createElement("label");
                etichetta.className = "list-group-item d-flex gap-2 align-items-start";
                const radio = document.createElement("input");
                radio.type = "radio";
                radio.name = "sceltaTeam";
                radio.className = "form-check-input";
                radio.onchange = () => { scelta = opzione.valore; continua.disabled = false; };
                const dettagli = document.createElement("span");
                dettagli.append(opzione.contenuto.cloneNode(true));
                etichetta.append(radio, dettagli);
                elenco.append(etichetta);
            }
            let confermata = false;
            continua.onclick = () => { confermata = true; modale.hide(); };
            finestra.addEventListener("hidden.bs.modal", () => risolvi(confermata ? scelta : null), { once: true });
            modale.show();
        });
    }

    function opzionePersona(persona: HTMLTemplateElement, mostraTeam: boolean): Opzione {
        const contenuto = persona.content.cloneNode(true) as DocumentFragment;
        if (mostraTeam && persona.dataset.team) {
            const appartenenza = document.createElement("span");
            appartenenza.className = "small ms-2";
            appartenenza.textContent = "ora in " + squadra.get(persona.dataset.team)!.nome;
            contenuto.append(appartenenza);
        }
        return {
            valore: persona.dataset.persona!, contenuto,
            gruppo: mostraTeam ? (persona.dataset.team ? "Altri team" : "Senza team") : undefined
        };
    }

    function scegliDestinazione(nome: string) {
        const opzioni = Array.from(squadra).filter(([id]) => id !== teamSelezionato).map(([id, team]) => ({
            valore: id,
            contenuto: document.createTextNode(team.nome + " · Capogruppo " + team.capogruppo
                + " · " + team.membri + (team.membri === "1" ? " membro" : " membri"))
        }));
        return scegli("Spostare " + nome + " in un altro team", opzioni, "Continua",
            "Scegli il team di destinazione. Lo spostamento è definitivo.");
    }

    async function modifica(persona: HTMLTemplateElement, destinazioneId: string, ruolo = "") {
        const { persona: id, nome, team: provenienzaId } = persona.dataset;
        const da = squadra.get(provenienzaId!);
        const a = squadra.get(destinazioneId);
        const ultimo = da?.membri === "1";
        const cambiaCapogruppo = da && !ultimo && da.capogruppoId === id;
        let sostituto: string | null = null;
        if (ultimo && Number(da.richiesteBloccanti) > 0) {
            azioni.mostraErrore("Il team ha richieste future ancora modificabili. L’archiviazione è bloccata.");
            return;
        }
        if (cambiaCapogruppo) {
            const idonei = persone.filter(p => p.dataset.team === provenienzaId && p.dataset.persona !== id && p.dataset.idoneo === "true");
            if (!idonei.length) {
                azioni.mostraErrore("Nessun membro a contratto può diventare capogruppo del team di provenienza.");
                return;
            }
            sostituto = await scegli("Scegli il nuovo capogruppo del " + da.nome,
                idonei.map(p => opzionePersona(p, false)),
                a ? "Sposta e nomina capogruppo" : "Rimuovi e nomina capogruppo",
                "Seleziona una persona per continuare.");
            if (!sostituto)
                return;
        }

        if (da) {
            const turni = gestione!.querySelector<HTMLTemplateElement>('template[data-turni="' + id + '"]')!;
            const righe = a
                ? ["Da " + da.nome + " (capogruppo " + da.capogruppo + ") → A " + a.nome
                    + " (capogruppo " + a.capogruppo + "). Lo spostamento è definitivo."]
                : [nome + " resterà nell’anagrafica senza team."];
            if (ultimo)
                righe.push(nome + " è l’ultimo membro. " + da.nome + " verrà archiviato. "
                    + da.futuri + " slot futuri del team saranno liberati. "
                    + "I turni passati o già iniziati e le ore restano nello storico.");
            righe.push(ultimo ? "Gli slot futuri assegnati con altri team resteranno invariati."
                : "Gli slot futuri già assegnati alla persona resteranno assegnati.");
            turni.content.querySelectorAll<HTMLElement>("span").forEach(t =>
                righe.push(t.textContent + (ultimo && t.dataset.team === provenienzaId ? " · verrà liberato" : " · resta assegnato")));
            if (!ultimo) {
                const responsabile = sostituto ? persone.find(p => p.dataset.persona === sostituto)!.dataset.nome : da.capogruppo;
                righe.push((sostituto ? "Nuovo capogruppo di " + da.nome + " · " : "Capogruppo di " + da.nome + " · ")
                    + responsabile + " riceverà un avviso.");
            }
            if (a)
                righe.push("Il capogruppo di " + a.nome + " riceverà un avviso.");
            const ok = await azioni.chiedi({
                titolo: a ? "Spostare definitivamente " + nome + "?" : "Rimuovere " + nome + " dal " + da.nome + "?",
                righe, distruttiva: ultimo || !a,
                pulsante: ultimo ? (a ? "Sposta ed elimina team" : "Rimuovi ed elimina team")
                    : a ? "Sposta definitivamente" : sostituto ? "Rimuovi e nomina capogruppo" : "Rimuovi dal team"
            });
            if (!ok)
                return;
        }

        const valori = {
            dipendenteId: id, provenienzaId, destinazioneId, nuovoCapogruppoId: sostituto, ruoloSezione: ruolo,
            versioneProvenienza: da?.versione, versioneDestinazione: a?.versione, confermata: da ? "true" : "false"
        };
        Object.entries(valori).forEach(([chiave, valore]) =>
            form.querySelector<HTMLInputElement>('[name="' + chiave + '"]')!.value = valore ?? "");
        form.requestSubmit();
    }

    document.querySelectorAll<HTMLButtonElement>("[data-aggiungi-membro]").forEach(bottone => {
        const dropdown = (window as any).bootstrap.Dropdown.getOrCreateInstance(bottone);
        const menu = bottone.parentElement!.querySelector<HTMLElement>("[data-elenco-aggiunta]")!;
        const ricerca = menu.querySelector<HTMLInputElement>("input[type=search]")!;
        const risultati = menu.querySelector<HTMLElement>("[data-risultati-aggiunta]")!;
        const candidati = persone.filter(p => p.dataset.ruolo === bottone.dataset.aggiungiMembro
            && p.dataset.team !== teamSelezionato && (!p.dataset.team || squadra.has(p.dataset.team)));
        function render() {
            risultati.replaceChildren();
            const filtri = ricerca.value.trim().toLocaleLowerCase("it").split(/\s+/);
            let gruppo: string | undefined;
            for (const persona of candidati.filter(p => filtri.every(f => p.dataset.nome!.toLocaleLowerCase("it").includes(f)))) {
                const opzione = opzionePersona(persona, true);
                if (gruppo !== opzione.gruppo) {
                    gruppo = opzione.gruppo;
                    const intestazione = document.createElement("div");
                    intestazione.className = "list-group-item list-group-item-secondary small fw-semibold";
                    intestazione.textContent = gruppo!;
                    risultati.append(intestazione);
                }
                const scegliPersona = document.createElement("button");
                scegliPersona.type = "button";
                scegliPersona.className = "list-group-item list-group-item-action";
                scegliPersona.append(opzione.contenuto);
                scegliPersona.onclick = async () => {
                    dropdown.hide();
                    await modifica(persona, teamSelezionato!, bottone.dataset.aggiungiMembro!);
                    bottone.focus();
                };
                risultati.append(scegliPersona);
            }
            if (!risultati.childElementCount)
                risultati.textContent = "Nessun risultato.";
        }
        ricerca.addEventListener("input", render);
        bottone.addEventListener("shown.bs.dropdown", () => {
            ricerca.value = "";
            render();
            ricerca.focus();
        });
    });

    document.querySelectorAll<HTMLButtonElement>("[data-sposta-membro], [data-rimuovi-membro]").forEach(bottone => {
        bottone.addEventListener("click", async () => {
            try {
                const { spostaMembro: sposta, rimuoviMembro: rimuovi } = bottone.dataset;
                const persona = persone.find(p => p.dataset.persona === (sposta || rimuovi));
                if (!persona || persona.dataset.team !== teamSelezionato) {
                    azioni.mostraErrore("Il lavoratore ha cambiato team. Ricarica la pagina.");
                    return;
                }
                const a = sposta ? await scegliDestinazione(persona.dataset.nome!) : "";
                if (a !== null)
                    await modifica(persona, a);
            } finally {
                bottone.focus();
            }
        });
    });
})();
