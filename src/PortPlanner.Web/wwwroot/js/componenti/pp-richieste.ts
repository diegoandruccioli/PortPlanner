(() => {
    const pagina = document.getElementById("richiesteRicevute")!;
    const azioni = PortPlanner.azioni<{ gettone: string }>(pagina, "richieste:" + location.pathname, 6000);
    azioni.mostraSalvato("Annulla", () => "Richiesta riportata in attesa.");

    pagina.addEventListener("click", async evento => {
        const pulsante = (evento.target as HTMLElement).closest<HTMLButtonElement>("[data-decisione]");
        if (!pulsante || pulsante.disabled)
            return;

        pagina.querySelectorAll<HTMLButtonElement>("[data-decisione]").forEach(bottone => bottone.disabled = true);
        await azioni.esegui(pulsante.dataset.decisione!, pulsante.dataset.id!,
            () => pulsante.dataset.testo!, esito => esito.gettone);
    });
})();
