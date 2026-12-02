namespace Supervisore.Home {
    export class indexVueModel {
        constructor(public model: Supervisore.Home.Server.indexViewModel) {
        }

        // Rilegge i dati senza ricaricare la pagina: la useranno gli aggiornamenti in tempo reale.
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
