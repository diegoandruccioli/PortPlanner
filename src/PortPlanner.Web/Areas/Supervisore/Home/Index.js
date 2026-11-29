"use strict";
var Supervisore;
(function (Supervisore) {
    var Home;
    (function (Home) {
        class indexVueModel {
            constructor(model) {
                this.model = model;
                // Rilegge i dati senza ricaricare la pagina: la useranno gli aggiornamenti in tempo reale.
                this.ricarica = async () => {
                    const risposta = await fetch(this.model.urlDati, {
                        headers: { 'Accept': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
                        credentials: "same-origin",
                    });
                    if (risposta.ok)
                        this.model = await risposta.json();
                };
            }
        }
        Home.indexVueModel = indexVueModel;
    })(Home = Supervisore.Home || (Supervisore.Home = {}));
})(Supervisore || (Supervisore = {}));
//# sourceMappingURL=Index.js.map