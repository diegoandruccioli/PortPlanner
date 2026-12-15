// Pagina 2.0: assegnare un team trascinandolo o con due clic, rimuoverlo, bloccare lo slot.
// Dopo ogni azione la pagina si ricarica e il toast con "Annulla" viene mostrato dopo il caricamento.
var Supervisore;
(function (Supervisore) {
    var DettaglioGiorno;
    (function (DettaglioGiorno) {
        const pagina = document.getElementById("dettaglioGiorno");
        // Il toast resta a lungo perché può elencare chi non è entrato nello slot.
        const azioni = PortPlanner.azioni(pagina, "pp-dettaglio-giorno", 10000);
        let teamScelto = null;
        function comando(slot) {
            return {
                barcaId: pagina.dataset.barcaId,
                data: pagina.dataset.data,
                slot: Number(slot.dataset.slot),
                teamAttualeId: slot.dataset.teamId || null
            };
        }
        // Esegue il comando e prepara il toast; "Annulla" rimette lo slot com'era.
        async function esegui(azione, slot, corpo, teamDopo, testo) {
            await azioni.esegui(azione, corpo, testo, esito => ({
                barcaId: corpo.barcaId,
                data: corpo.data,
                slot: corpo.slot,
                teamAttualeId: teamDopo(esito),
                precedente: esito.precedente,
                nonLavorativo: esito.eraNonLavorativo,
                richiestaIds: esito.richiestaIds,
                avvisiIds: esito.avvisiIds,
                notificaIds: esito.notificaIds
            }));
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
            const card = pagina.querySelector(`[data-team-card="${CSS.escape(teamId)}"]`);
            if (!card)
                return;
            const nome = card.dataset.nome;
            const attuale = slot.dataset.teamNome;
            const gestoreId = pagina.dataset.gestoreId;
            const gestore = pagina.dataset.gestoreNome;
            const barcaDiAltri = !!gestoreId && gestoreId !== teamId;
            const bloccato = slot.dataset.bloccato === "true";
            if (slot.dataset.teamId === teamId) {
                azioni.mostraErrore(`${nome} è già in questo slot.`);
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
                if (barcaDiAltri)
                    righe.push("Il capogruppo gestore della barca riceverà un avviso informativo.");
                const si = await azioni.chiedi({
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
                if (esito.avvisiIds.length > 0) {
                    parti.push(esito.avvisiIds.length === 1 ? "1 persona con avvisi" : `${esito.avvisiIds.length} persone con avvisi`);
                    parti.push(`${esito.capigruppoAvvisati.join(" e ")} ${esito.capigruppoAvvisati.length === 1 ? "avvisato" : "avvisati"}`);
                }
                return parti.join(" · ");
            });
        }
        async function rimuovi(slot) {
            const nome = slot.dataset.teamNome;
            const si = await azioni.chiedi({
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
            const gestoreId = pagina.dataset.gestoreId;
            if (delCapogruppo) {
                const righe = [pagina.dataset.sottotitolo];
                if (delCapogruppo)
                    righe.push(`Lo slot è stato scelto dal capogruppo: ${nome} e le sue persone verranno tolti.`);
                if (gestoreId)
                    righe.push("Il capogruppo gestore della barca riceverà un avviso informativo.");
                const si = await azioni.chiedi({
                    titolo: `Segnare lo slot ${intervallo(slot)} come non lavorativo?`,
                    righe: [...righe, ...sulleRichieste(slot)],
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
            var _a, _b, _c;
            const card = (_b = (_a = evento.target).closest) === null || _b === void 0 ? void 0 : _b.call(_a, "[data-team-card]");
            if (card)
                (_c = evento.dataTransfer) === null || _c === void 0 ? void 0 : _c.setData("text/plain", card.dataset.teamCard);
        });
        // Solo gli slot modificabili accettano il rilascio.
        function destinazione(evento) {
            var _a, _b;
            return (_b = (_a = evento.target).closest) === null || _b === void 0 ? void 0 : _b.call(_a, "[data-slot][data-modificabile='si']");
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
            var _a, _b;
            const slot = destinazione(evento);
            if (slot) {
                evento.preventDefault();
                slot.classList.remove("bg-primary-subtle");
                assegna(slot, (_b = (_a = evento.dataTransfer) === null || _a === void 0 ? void 0 : _a.getData("text/plain")) !== null && _b !== void 0 ? _b : "");
            }
        });
        // Le icone con nota (anomalia, scudo, altro sito, barca gestita).
        pagina.querySelectorAll('[data-bs-toggle="popover"]').forEach(b => bootstrap.Popover.getOrCreateInstance(b));
        azioni.mostraSalvato("Ripristina", esito => "Operazione annullata" + (esito.esclusi.length > 0 ? ` · non rientrati: ${esito.esclusi.join(", ")}` : ""));
    })(DettaglioGiorno = Supervisore.DettaglioGiorno || (Supervisore.DettaglioGiorno = {}));
})(Supervisore || (Supervisore = {}));
//# sourceMappingURL=Index.js.map