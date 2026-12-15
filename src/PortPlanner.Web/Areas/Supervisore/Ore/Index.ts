declare var bootstrap: any;

// Ore e straordinari: dal menu ⋯ di un turno già iniziato nel riepilogo di una persona si può segnarlo come non svolto.
// La finestra del riepilogo si nasconde mentre si chiede conferma (Annulla la riapre); dopo il comando la pagina si
// ricarica, il riepilogo si riapre dall'indirizzo e il toast con "Annulla" compare dopo il caricamento.
namespace Supervisore.Ore {

    interface Anteprima {
        nomeDipendente: string;
        turno: string;
        oreSettimanaPrima: number;
        oreSettimanaDopo: number;
        oreMesePrima: number;
        oreMeseDopo: number;
    }

    interface Esito {
        assegnazionePersonaId: string;
        nomeDipendente: string;
        data: string;
        notificaIds: string[];
    }

    const riepilogo = document.getElementById("riepilogoIndividualeOre");
    if (riepilogo) {
        const finestra = riepilogo;
        const azioni = PortPlanner.azioni<Esito>(finestra, "pp-ore-non-svolto", 10000);

        function giorno(data: string): string {
            const testo = new Date(data + "T00:00:00").toLocaleDateString("it-IT", { weekday: "short", day: "numeric" });
            return testo.charAt(0).toUpperCase() + testo.slice(1);
        }

        async function anteprima(id: string): Promise<Anteprima> {
            const risposta = await fetch(finestra.dataset.urlAnteprimaNonSvolto + "?id=" + encodeURIComponent(id),
                { credentials: "same-origin", headers: { "Accept": "application/json" } });
            if (!risposta.ok) {
                const problema = await risposta.json().catch(() => null);
                throw new Error(problema?.errore ?? "Operazione non riuscita: ricarica la pagina.");
            }
            return await risposta.json();
        }

        async function segna(id: string) {
            let dati: Anteprima;
            try {
                dati = await anteprima(id);
            } catch (errore) {
                azioni.mostraErrore(errore.message);
                return;
            }

            // Si nasconde il riepilogo senza perdere il lavoratore nell'indirizzo (vedi Index.cshtml).
            finestra.dataset.inConferma = "si";
            const modale = bootstrap.Modal.getOrCreateInstance(finestra);
            await new Promise<void>(risolvi => {
                finestra.addEventListener("hidden.bs.modal", () => risolvi(), { once: true });
                modale.hide();
            });

            const confermato = await azioni.chiedi({
                titolo: "Segnare il turno come non svolto?",
                righe: [
                    `${dati.nomeDipendente} · ${dati.turno}`,
                    `Le ore scendono: settimana da ${dati.oreSettimanaPrima} h a ${dati.oreSettimanaDopo} h, mese da ${dati.oreMesePrima} h a ${dati.oreMeseDopo} h.`,
                    `${dati.nomeDipendente} viene avvisato: riceve la notifica «Correzione delle tue ore».`,
                    "Si può annullare: «Annulla» nel messaggio di conferma ripristina le ore."
                ],
                pulsante: "Segna come non svolto",
                distruttiva: true
            });

            if (!confermato) {
                delete finestra.dataset.inConferma;
                modale.show();
                return;
            }

            await azioni.esegui("SegnaNonSvolto", { assegnazionePersonaId: id },
                esito => `Turno di ${giorno(esito.data)} segnato come non svolto · ${esito.nomeDipendente} avvisato`,
                esito => ({ assegnazionePersonaId: esito.assegnazionePersonaId, notificaIds: esito.notificaIds }));
        }

        // Il menu ⋯ sta in una tabella con scorrimento: il menu a posizione fissa non viene tagliato.
        finestra.querySelectorAll("[data-bs-toggle=dropdown]").forEach(pulsante =>
            bootstrap.Dropdown.getOrCreateInstance(pulsante, { popperConfig: (predefinita: any) => ({ ...predefinita, strategy: "fixed" }) }));

        finestra.addEventListener("click", evento => {
            const voce = (<HTMLElement>evento.target).closest<HTMLElement>("[data-non-svolto]");
            if (voce)
                segna(voce.dataset.nonSvolto!);
        });

        azioni.mostraSalvato("AnnullaNonSvolto", esito =>
            `Turno di ${giorno(esito.data)} ripristinato: le ore di ${esito.nomeDipendente} tornano come prima`);
    }
}
