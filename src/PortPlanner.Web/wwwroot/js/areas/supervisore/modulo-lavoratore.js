(() => {
    const anagrafica = document.getElementById("anagraficaLavoratore");
    const avviso = document.getElementById("avvisoAnagrafica");
    const stato = () => JSON.stringify(Array.from(new FormData(anagrafica)));
    const statoIniziale = stato();
    const haModifiche = () => anagrafica.dataset.errori === "true" || stato() !== statoIniziale;

    anagrafica.addEventListener("input", () => {
        if (!haModifiche()) {
            avviso.hidden = true;
        }
    });

    document.querySelectorAll("form[data-salvataggio-secondario]").forEach(form => {
        form.addEventListener("submit", evento => {
            if (haModifiche()) {
                evento.preventDefault();
                avviso.hidden = false;
                avviso.focus();
            }
        });
    });
})();
