(() => {
    const pagina = document.getElementById("liveSito");
    const chiudi = pagina.querySelector(".btn-close");
    pagina.addEventListener("hidden.bs.modal", () => location.assign(chiudi.href));
    bootstrap.Modal.getOrCreateInstance(pagina).show();
})();
//# sourceMappingURL=pp-live-sito.js.map