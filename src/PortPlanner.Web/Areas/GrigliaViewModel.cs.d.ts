//#hash:VmYmPOen6/o=
declare module PortPlanner.Griglia.Server {
	/** I pezzi della griglia sito per giorno, comuni alle Home e alla Pianificazione. Li disegna il componente pp-griglia. */
	interface colonnaGrigliaViewModel {
		etichetta: string;
		oggi: boolean;
	}
	interface rigaGrigliaViewModel {
		nome: string;
		barre: PortPlanner.Griglia.Server.barraGrigliaViewModel[];
		/** Una per colonna. */
		celle: PortPlanner.Griglia.Server.cellaGrigliaViewModel[];
	}
	interface barraGrigliaViewModel {
		etichetta: string;
		/** Colonna di partenza (la prima è 0) e numero di colonne occupate. */
		inizio: number;
		durata: number;
		url: string;
	}
	interface cellaGrigliaViewModel {
		/** Vuoto se la cella non si può aprire. */
		url: string;
		evidenziata: boolean;
		numeroTeam: number;
		/** Il testo letto da chi non vede la griglia. */
		descrizione: string;
	}
}
declare module server {
	interface grigliaViewModel {
	}
}
