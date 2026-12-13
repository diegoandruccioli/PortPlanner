declare var signalR: any;

namespace PortPlanner {
    const gestoriPerEvento: { [evento: string]: (() => any)[] } = {};
    const debounce: { [evento: string]: number } = {};
    let connessione: any;
    let timerRipristino: number | undefined;
    let avvioInCorso = false;
    let ricaricaPendente = false;

    function esegui(gestore: () => any) {
        try {
            Promise.resolve(gestore()).catch(errore => console.error("Errore nell'aggiornamento in tempo reale", errore));
        } catch (errore) {
            console.error("Errore nell'aggiornamento in tempo reale", errore);
        }
    }

    function rileggiTutti() {
        Object.keys(gestoriPerEvento).forEach(evento => {
            clearTimeout(debounce[evento]);
            gestoriPerEvento[evento].forEach(esegui);
        });
    }

    function interrompiRipristino() {
        clearTimeout(timerRipristino);
        timerRipristino = undefined;
    }

    function programmaRipristino() {
        if (timerRipristino !== undefined) return;
        timerRipristino = window.setTimeout(() => {
            timerRipristino = undefined;
            rileggiTutti();
            if (connessione.state === signalR.HubConnectionState.Disconnected)
                avvia();
            programmaRipristino();
        }, 30000);
    }

    async function avvia() {
        if (avvioInCorso || connessione.state !== signalR.HubConnectionState.Disconnected) return;
        avvioInCorso = true;
        try {
            await connessione.start();
            if (timerRipristino !== undefined) {
                interrompiRipristino();
                rileggiTutti();
            }
        } catch (errore) {
            console.error("Connessione in tempo reale non disponibile", errore);
            programmaRipristino();
        } finally {
            avvioInCorso = false;
        }
    }

    export function tempoReale(gestori: { [evento: string]: () => any }) {
        if (!connessione) {
            connessione = new signalR.HubConnectionBuilder()
                .withUrl("/hub/portplanner").withAutomaticReconnect().build();
            connessione.onreconnecting(programmaRipristino);
            connessione.onclose(programmaRipristino);
            connessione.onreconnected(() => {
                interrompiRipristino();
                rileggiTutti();
            });
            document.addEventListener("visibilitychange", () => {
                if (document.visibilityState === "visible") rileggiTutti();
            });
            avvia();
        }
        Object.keys(gestori).forEach(evento => {
            if (!gestoriPerEvento[evento]) {
                gestoriPerEvento[evento] = [];
                connessione.on(evento, () => {
                    clearTimeout(debounce[evento]);
                    debounce[evento] = window.setTimeout(() => {
                        gestoriPerEvento[evento].forEach(esegui);
                    }, 300);
                });
            }
            gestoriPerEvento[evento].push(gestori[evento]);
        });
    }

    export function ricaricaQuandoLibera() {
        if (ricaricaPendente) return;
        ricaricaPendente = true;
        function controlla() {
            const attivo = document.activeElement;
            if (document.querySelector(".modal.show, .toast.show") ||
                (attivo && /^(INPUT|TEXTAREA|SELECT)$/.test(attivo.tagName))) {
                window.setTimeout(controlla, 2000);
                return;
            }
            location.reload();
        }
        controlla();
    }
}
