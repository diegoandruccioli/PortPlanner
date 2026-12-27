namespace Capogruppo.Home {
    export class indexVueModel {
        constructor(public model: Capogruppo.Home.Server.homeIndexViewModel) {
        }

        public ricarica = async () => {
            const risposta = await fetch(this.model.urlDati, {
                headers: { 'Accept': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
                credentials: "same-origin",
            });

            if (risposta.ok)
                this.model = await risposta.json();
        }
    }
}
