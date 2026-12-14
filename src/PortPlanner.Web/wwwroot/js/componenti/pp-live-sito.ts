declare var bootstrap: any;

(() => {
    const pagina = document.getElementById("liveSito")!;
    const chiudi = pagina.querySelector<HTMLAnchorElement>(".btn-close")!;
    pagina.addEventListener("hidden.bs.modal", () => location.assign(chiudi.href));
    bootstrap.Modal.getOrCreateInstance(pagina).show();
})();
