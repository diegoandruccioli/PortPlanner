namespace Supervisore.Home {
    export class indexVueModel {
        // Quanti giorni mostra la griglia: 7 oppure 31.
        public giorni: number;

        constructor(public model: Supervisore.Home.Server.indexViewModel) {
            this.giorni = location.hash === "#31" ? 31 : 7;
        }

        // La scelta resta nell'indirizzo, così torna con il tasto Indietro e ricaricando la pagina.
        public cambiaPeriodo = (giorni: number) => {
            this.giorni = giorni;
            history.replaceState(null, "", giorni === 31 ? "#31" : location.pathname + location.search);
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
