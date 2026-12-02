// Le azioni delle pagine di pianificazione: inviare un comando, chiedere conferma e mostrare il toast con
// "Annulla". Dopo ogni comando la pagina si ricarica e il toast compare dopo il caricamento.
// La finestra e il toast stanno nella view parziale _ConfermaEAvviso.
var PortPlanner;
(function (PortPlanner) {
    // Gli indirizzi dei comandi stanno nella pagina, in attributi data-url-nome.
    function azioni(pagina, chiave, durata) {
        const bootstrapGlobale = window.bootstrap;
        async function invia(azione, corpo) {
            var _a;
            const gettone = pagina.querySelector("input[name=__RequestVerificationToken]");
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
                throw new Error((_a = problema === null || problema === void 0 ? void 0 : problema.errore) !== null && _a !== void 0 ? _a : "Operazione non riuscita: ricarica la pagina.");
            }
            return await risposta.json();
        }
        function ricaricaCon(avviso) {
            sessionStorage.setItem(chiave, JSON.stringify(avviso));
            location.reload();
        }
        // Esegue il comando e prepara il toast; "perAnnullare" dice cosa rimandare se si preme "Annulla".
        async function esegui(azione, corpo, testo, perAnnullare) {
            try {
                const esito = await invia(azione, corpo);
                ricaricaCon({ testo: testo(esito), annulla: perAnnullare(esito) });
            }
            catch (errore) {
                ricaricaCon({ testo: errore.message, errore: true });
            }
        }
        function chiedi(conferma) {
            const finestra = document.getElementById("conferma");
            finestra.querySelector(".modal-title").textContent = conferma.titolo;
            finestra.querySelector(".modal-body").replaceChildren(...conferma.righe.map(riga => {
                const p = document.createElement("p");
                p.textContent = riga;
                return p;
            }));
            const si = finestra.querySelector("[data-conferma]");
            si.textContent = conferma.pulsante;
            si.classList.toggle("btn-danger", !!conferma.distruttiva);
            si.classList.toggle("btn-primary", !conferma.distruttiva);
            const modale = bootstrapGlobale.Modal.getOrCreateInstance(finestra);
            return new Promise(risolvi => {
                let risposta = false;
                si.onclick = () => { risposta = true; modale.hide(); };
                finestra.addEventListener("hidden.bs.modal", () => risolvi(risposta), { once: true });
                modale.show();
            });
        }
        function mostra(avviso, annulla) {
            const toast = document.getElementById("avviso");
            toast.classList.toggle("text-bg-success", !avviso.errore);
            toast.classList.toggle("text-bg-danger", !!avviso.errore);
            toast.querySelector("[data-icona]").className = avviso.errore ? "fa-solid fa-circle-exclamation me-2" : "fa-solid fa-check me-2";
            toast.querySelector("[data-testo]").textContent = avviso.testo;
            const pulsante = toast.querySelector("[data-annulla]");
            pulsante.hidden = !annulla;
            pulsante.onclick = annulla !== null && annulla !== void 0 ? annulla : null;
            bootstrapGlobale.Toast.getOrCreateInstance(toast, { delay: durata }).show();
        }
        // Il toast lasciato dall'azione precedente: "Annulla" manda il comando indicato.
        function mostraSalvato(azioneAnnulla, testoAnnullato) {
            const salvato = sessionStorage.getItem(chiave);
            if (!salvato)
                return;
            sessionStorage.removeItem(chiave);
            const avviso = JSON.parse(salvato);
            mostra(avviso, !avviso.annulla ? null : async () => {
                try {
                    const esito = await invia(azioneAnnulla, avviso.annulla);
                    ricaricaCon({ testo: testoAnnullato(esito) });
                }
                catch (errore) {
                    ricaricaCon({ testo: errore.message, errore: true });
                }
            });
        }
        return {
            esegui: esegui,
            chiedi: chiedi,
            mostraAnnullabile: (testo, annulla) => mostra({ testo: testo }, annulla),
            mostraErrore: (testo) => mostra({ testo: testo, errore: true }),
            mostraSalvato: mostraSalvato
        };
    }
    PortPlanner.azioni = azioni;
})(PortPlanner || (PortPlanner = {}));
//# sourceMappingURL=pp-azioni.js.map