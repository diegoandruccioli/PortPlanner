const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const path = require("node:path");

function ambiente() {
    let tempo = 0;
    let prossimo = 1;
    const timer = new Map();
    const ascoltatori = {};
    const eventi = {};
    const connessione = {
        state: "Disconnected",
        startCalls: 0,
        fallisce: false,
        on(nome, callback) { (eventi[nome] ??= []).push(callback); },
        onclose(callback) { this.chiusura = callback; },
        onreconnecting(callback) { this.riconnessione = callback; },
        onreconnected(callback) { this.riconnesso = callback; },
        async start() {
            this.startCalls++;
            if (this.fallisce) throw new Error("offline");
            this.state = "Connected";
        }
    };
    const document = {
        visibilityState: "visible",
        activeElement: null,
        occupato: false,
        querySelector() { return this.occupato ? {} : null; },
        addEventListener(nome, callback) { ascoltatori[nome] = callback; }
    };
    const location = { ricariche: 0, reload() { this.ricariche++; } };
    let costruite = 0;
    class Builder {
        constructor() { costruite++; }
        withUrl(url) { assert.equal(url, "/hub/portplanner"); return this; }
        withAutomaticReconnect() { return this; }
        build() { return connessione; }
    }
    const context = {
        signalR: { HubConnectionBuilder: Builder, HubConnectionState: { Disconnected: "Disconnected" } },
        document, location, console: { warn() {}, error() {} },
        setTimeout(callback, ritardo) {
            const id = prossimo++;
            timer.set(id, { callback, scadenza: tempo + ritardo });
            return id;
        },
        clearTimeout(id) { timer.delete(id); }
    };
    context.window = context;
    vm.runInNewContext(fs.readFileSync(path.join(__dirname,
        "../PortPlanner.Web/wwwroot/js/componenti/pp-tempo-reale.js"), "utf8"), context);
    async function avanza(ms) {
        const fine = tempo + ms;
        while (true) {
            const prossimoTimer = [...timer.entries()]
                .filter(([, value]) => value.scadenza <= fine)
                .sort((a, b) => a[1].scadenza - b[1].scadenza)[0];
            if (!prossimoTimer) break;
            tempo = prossimoTimer[1].scadenza;
            timer.delete(prossimoTimer[0]);
            prossimoTimer[1].callback();
            await new Promise(setImmediate);
        }
        tempo = fine;
    }
    return { api: context.PortPlanner, connessione, document, location, eventi, ascoltatori,
        costruite: () => costruite, avanza };
}

test("una sola connessione, debounce per evento e isolamento degli errori", async () => {
    const a = ambiente();
    let prima = 0, seconda = 0, altro = 0;
    a.api.tempoReale({ HomeAggiornata: () => { prima++; throw new Error("errore"); } });
    a.api.tempoReale({ HomeAggiornata: async () => { seconda++; throw new Error("errore asincrono"); }, AvvisiCambiati: () => { altro++; } });
    await Promise.resolve();
    assert.equal(a.costruite(), 1);
    assert.equal(a.connessione.startCalls, 1);
    for (let i = 0; i < 3; i++)
        for (const callback of a.eventi.HomeAggiornata) callback();
    for (const callback of a.eventi.AvvisiCambiati) callback();
    await a.avanza(299);
    assert.deepEqual([prima, seconda, altro], [0, 0, 0]);
    await a.avanza(1);
    assert.deepEqual([prima, seconda, altro], [1, 1, 1]);
});

test("fallback e riconnessione rileggono tutti i gestori senza start concorrenti", async () => {
    const a = ambiente();
    let letture = 0;
    a.connessione.fallisce = true;
    a.api.tempoReale({ HomeAggiornata: () => { letture++; } });
    await new Promise(setImmediate);
    assert.equal(a.connessione.startCalls, 1);
    await a.avanza(30000);
    assert.equal(letture, 1);
    assert.equal(a.connessione.startCalls, 2);
    a.connessione.fallisce = false;
    await a.avanza(30000);
    assert.equal(letture, 3);
    assert.equal(a.connessione.startCalls, 3);
    a.connessione.riconnessione();
    await a.avanza(30000);
    assert.equal(letture, 4);
    a.connessione.riconnesso();
    await Promise.resolve();
    assert.equal(letture, 5);
    a.ascoltatori.visibilitychange();
    await Promise.resolve();
    assert.equal(letture, 6);
    await a.avanza(30000);
    assert.equal(letture, 6);
});

test("ricarica differita attende modali, toast e focus senza duplicare i timer", async () => {
    const a = ambiente();
    a.document.occupato = true;
    a.api.ricaricaQuandoLibera();
    a.api.ricaricaQuandoLibera();
    await a.avanza(2000);
    assert.equal(a.location.ricariche, 0);
    a.document.occupato = false;
    a.document.activeElement = { tagName: "INPUT" };
    await a.avanza(2000);
    assert.equal(a.location.ricariche, 0);
    a.document.activeElement = null;
    await a.avanza(2000);
    assert.equal(a.location.ricariche, 1);
});
