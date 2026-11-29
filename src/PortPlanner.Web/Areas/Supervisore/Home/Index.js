"use strict";
var Supervisore;
(function (Supervisore) {
    var Home;
    (function (Home) {
        class indexVueModel {
            constructor(model) {
                this.model = model;
                // La scelta resta nell'indirizzo, così torna con il tasto Indietro e ricaricando la pagina.
                this.cambiaPeriodo = (giorni) => {
                    this.giorni = giorni;
                    history.replaceState(null, "", giorni === 31 ? "#31" : location.pathname + location.search);
                };
                // Rilegge i dati senza ricaricare la pagina: la useranno gli aggiornamenti in tempo reale.
                this.ricarica = async () => {
                    const risposta = await fetch(this.model.urlDati, {
                        headers: { 'Accept': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
                        credentials: "same-origin",
                    });
                    if (risposta.ok)
                        this.model = await risposta.json();
                };
                this.giorni = location.hash === "#31" ? 31 : 7;
            }
        }
        Home.indexVueModel = indexVueModel;
    })(Home = Supervisore.Home || (Supervisore.Home = {}));
})(Supervisore || (Supervisore = {}));
//# sourceMappingURL=Index.js.map