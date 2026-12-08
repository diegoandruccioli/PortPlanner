var Capogruppo;
(function (Capogruppo) {
    var Home;
    (function (Home) {
        class indexVueModel {
            constructor(model) {
                this.model = model;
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
    })(Home = Capogruppo.Home || (Capogruppo.Home = {}));
})(Capogruppo || (Capogruppo = {}));
//# sourceMappingURL=Index.js.map