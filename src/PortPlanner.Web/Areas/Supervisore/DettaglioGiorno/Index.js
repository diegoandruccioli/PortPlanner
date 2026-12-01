"use strict";
// Pagina 2.0: assegnare un team trascinandolo o con due clic, rimuoverlo, bloccare lo slot.
// Dopo ogni azione la pagina si ricarica e il toast con "Annulla" viene mostrato dopo il caricamento.
var Supervisore;
(function (Supervisore) {
    var DettaglioGiorno;
    (function (DettaglioGiorno) {
        const chiaveAvviso = "pp-dettaglio-giorno";
        const pagina = document.getElementById("dettaglioGiorno");
        let teamScelto = null;
        function indirizzo(azione) {
            return pagina.dataset["url" + azione];
        }
        async function invia(azione, corpo) {
            var _a;
            const gettone = pagina.querySelector("input[name=__RequestVerificationToken]");
            const risposta = await fetch(indirizzo(azione), {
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
        function comando(slot) {
            return {
                barcaId: pagina.dataset.barcaId,
                data: pagina.dataset.data,
                slot: Number(slot.dataset.slot),
                teamAttualeId: slot.dataset.teamId || null
            };
        }
        function ricaricaCon(avviso) {
            sessionStorage.setItem(chiaveAvviso, JSON.stringify(avviso));
            location.reload();
        }
        // Esegue il comando e prepara il toast; "Annulla" rimette lo slot com'era.
        async function esegui(azione, slot, corpo, teamDopo, testo) {
            try {
                const esito = await invia(azione, corpo);
                ricaricaCon({
                    testo: testo(esito),
                    annulla: {
                        barcaId: corpo.barcaId,
                        data: corpo.data,
                        slot: corpo.slot,
                        teamAttualeId: teamDopo(esito),
                        precedente: esito.precedente,
                        nonLavorativo: esito.eraNonLavorativo,
                        richiestaIds: esito.richiestaIds
                    }
                });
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
            const modale = bootstrap.Modal.getOrCreateInstance(finestra);
            return new Promise(risolvi => {
                let risposta = false;
                si.onclick = () => { risposta = true; modale.hide(); };
                finestra.addEventListener("hidden.bs.modal", () => risolvi(risposta), { once: true });
                modale.show();
            });
        }
        function intervallo(slot) {
            return slot.dataset.orario;
        }
        // La riga da aggiungere a una conferma quando togliere il turno annulla delle richieste.
        function sulleRichieste(slot) {
            const quante = Number(slot.dataset.richieste);
            if (!quante)
                return [];
            return [quante === 1 ? "1 richiesta in attesa verrà annullata." : `${quante} richieste in attesa verranno annullate.`];
        }
        async function assegna(slot, teamId) {
            const card = pagina.querySelector(`[data-team-card="${teamId}"]`);
            if (!card)
                return;
            const nome = card.dataset.nome;
            const attuale = slot.dataset.teamNome;
            const gestoreId = pagina.dataset.gestoreId;
            const gestore = pagina.dataset.gestoreNome;
            const barcaDiAltri = !!gestoreId && gestoreId !== teamId;
            const bloccato = slot.dataset.bloccato === "true";
            if (slot.dataset.teamId === teamId) {
                mostra({ testo: `${nome} è già in questo slot.`, errore: true });
                return;
            }
            if (attuale || barcaDiAltri) {
                const righe = [pagina.dataset.sottotitolo];
                if (attuale) {
                    righe.push(`Team attuale: ${attuale}${slot.dataset.anomalia === "true" ? " (con anomalia)" : ""} → nuovo team: ${nome}.`);
                    righe.push(`Le persone di ${attuale} in questo slot verranno tolte.`);
                    righe.push(...sulleRichieste(slot));
                }
                if (barcaDiAltri)
                    righe.push(`Questa barca è gestita dal ${gestore}.`);
                const si = await chiedi({
                    titolo: attuale ? `Sostituire il team nello slot ${intervallo(slot)}?` : `Inserire ${nome} nello slot ${intervallo(slot)}?`,
                    righe: righe,
                    pulsante: attuale ? (barcaDiAltri ? "Sostituisci comunque" : "Sostituisci") : "Inserisci comunque"
                });
                if (!si)
                    return;
            }
            const corpo = { ...comando(slot), teamId: teamId };
            await esegui("Assegna", slot, corpo, () => teamId, esito => {
                const parti = [`${nome} assegnato allo slot ${intervallo(slot)}`];
                if (esito.numeroPersone === 0)
                    parti.push("nessuno poteva entrare, lo slot è vuoto");
                if (esito.esclusi.length > 0)
                    parti.push(`fuori: ${esito.esclusi.join(", ")}`);
                if (bloccato)
                    parti.push("attenzione: slot non lavorativo per il team gestore");
                return parti.join(" · ");
            });
        }
        async function rimuovi(slot) {
            const nome = slot.dataset.teamNome;
            const si = await chiedi({
                titolo: `Rimuovere ${nome} dallo slot ${intervallo(slot)}?`,
                righe: [pagina.dataset.sottotitolo, `Le persone di ${nome} in questo slot verranno tolte.`, ...sulleRichieste(slot)],
                pulsante: "Rimuovi"
            });
            if (si)
                await esegui("Rimuovi", slot, comando(slot), () => null, () => `${nome} rimosso dallo slot ${intervallo(slot)}`);
        }
        async function blocca(slot) {
            const nome = slot.dataset.teamNome;
            const delCapogruppo = !!nome && slot.dataset.origine === "Capogruppo";
            if (delCapogruppo) {
                const si = await chiedi({
                    titolo: `Segnare lo slot ${intervallo(slot)} come non lavorativo?`,
                    righe: [pagina.dataset.sottotitolo, `Lo slot è stato scelto dal capogruppo: ${nome} e le sue persone verranno tolti.`,
                        ...sulleRichieste(slot)],
                    pulsante: "Blocca comunque"
                });
                if (!si)
                    return;
            }
            // Il turno inserito dal supervisore resta nello slot, quello del capogruppo no.
            const teamDopo = delCapogruppo ? null : slot.dataset.teamId || null;
            await esegui("Blocca", slot, comando(slot), () => teamDopo, () => `Slot ${intervallo(slot)} segnato come non lavorativo`);
        }
        async function sblocca(slot) {
            await esegui("Sblocca", slot, comando(slot), () => slot.dataset.teamId || null, () => `Slot ${intervallo(slot)} di nuovo lavorabile`);
        }
        async function annulla(corpo) {
            try {
                const esito = await invia("Ripristina", corpo);
                const fuori = esito.esclusi.length > 0 ? ` · non rientrati: ${esito.esclusi.join(", ")}` : "";
                ricaricaCon({ testo: "Operazione annullata" + fuori });
            }
            catch (errore) {
                ricaricaCon({ testo: errore.message, errore: true });
            }
        }
        function mostra(avviso) {
            const toast = document.getElementById("avviso");
            toast.classList.toggle("text-bg-success", !avviso.errore);
            toast.classList.toggle("text-bg-danger", !!avviso.errore);
            toast.querySelector("[data-icona]").className = avviso.errore ? "fa-solid fa-circle-exclamation me-2" : "fa-solid fa-check me-2";
            toast.querySelector("[data-testo]").textContent = avviso.testo;
            const pulsante = toast.querySelector("[data-annulla]");
            pulsante.hidden = !avviso.annulla;
            pulsante.onclick = () => annulla(avviso.annulla);
            bootstrap.Toast.getOrCreateInstance(toast, { delay: 10000 }).show();
        }
        // Il clic sulla card di un team la seleziona; poi compare "Metti qui" sugli slot.
        function scegli(card) {
            teamScelto = teamScelto === card ? null : card;
            pagina.querySelectorAll("[data-team-card]").forEach(c => {
                var _a;
                const scelta = c === teamScelto;
                c.classList.toggle("border-primary", scelta);
                (_a = c.querySelector("[data-scegli]")) === null || _a === void 0 ? void 0 : _a.setAttribute("aria-pressed", String(scelta));
            });
            pagina.querySelectorAll("[data-metti]").forEach(b => {
                b.hidden = !teamScelto;
                if (teamScelto)
                    b.querySelector("span").textContent = `Metti qui ${teamScelto.dataset.nome}`;
            });
        }
        pagina.addEventListener("click", evento => {
            const elemento = evento.target;
            const slot = elemento.closest("[data-slot]");
            if (elemento.closest("[data-scegli]"))
                scegli(elemento.closest("[data-team-card]"));
            else if (elemento.closest("[data-metti]") && teamScelto)
                assegna(slot, teamScelto.dataset.teamCard);
            else if (elemento.closest("[data-rimuovi]"))
                rimuovi(slot);
            else if (elemento.closest("[data-blocca]"))
                blocca(slot);
            else if (elemento.closest("[data-sblocca]"))
                sblocca(slot);
        });
        pagina.addEventListener("dragstart", evento => {
            var _a, _b;
            const card = (_b = (_a = evento.target).closest) === null || _b === void 0 ? void 0 : _b.call(_a, "[data-team-card]");
            if (card)
                evento.dataTransfer.setData("text/plain", card.dataset.teamCard);
        });
        // Solo gli slot modificabili accettano il rilascio.
        function destinazione(evento) {
            var _a, _b;
            return (_b = (_a = evento.target).closest) === null || _b === void 0 ? void 0 : _b.call(_a, "[data-slot][data-modificabile]");
        }
        pagina.addEventListener("dragover", evento => {
            const slot = destinazione(evento);
            if (slot) {
                evento.preventDefault();
                slot.classList.add("bg-primary-subtle");
            }
        });
        pagina.addEventListener("dragleave", evento => {
            const slot = destinazione(evento);
            if (slot && !slot.contains(evento.relatedTarget))
                slot.classList.remove("bg-primary-subtle");
        });
        pagina.addEventListener("drop", evento => {
            const slot = destinazione(evento);
            if (slot) {
                evento.preventDefault();
                slot.classList.remove("bg-primary-subtle");
                assegna(slot, evento.dataTransfer.getData("text/plain"));
            }
        });
        // Le icone con nota (anomalia, scudo, altro sito, barca gestita).
        pagina.querySelectorAll('[data-bs-toggle="popover"]').forEach(b => bootstrap.Popover.getOrCreateInstance(b));
        const salvato = sessionStorage.getItem(chiaveAvviso);
        if (salvato) {
            sessionStorage.removeItem(chiaveAvviso);
            mostra(JSON.parse(salvato));
        }
    })(DettaglioGiorno = Supervisore.DettaglioGiorno || (Supervisore.DettaglioGiorno = {}));
})(Supervisore || (Supervisore = {}));
//# sourceMappingURL=Index.js.map