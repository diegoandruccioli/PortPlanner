(() => {
    const pagina = document.getElementById("richiesteRicevute");
    const azioni = PortPlanner.azioni(pagina, "richieste:" + location.pathname, 6000);
    azioni.mostraSalvato("Annulla", () => "Richiesta riportata in attesa.");
    pagina.addEventListener("click", async (evento) => {
        const pulsante = evento.target.closest("[data-decisione]");
        if (!pulsante || pulsante.disabled)
            return;
        pagina.querySelectorAll("[data-decisione]").forEach(bottone => bottone.disabled = true);
        await azioni.esegui(pulsante.dataset.decisione, pulsante.dataset.id, () => pulsante.dataset.testo, esito => esito.gettone);
    });
})();
//# sourceMappingURL=pp-richieste.js.map