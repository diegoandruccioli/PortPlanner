//#hash:KoVQi1xOGAU=
declare module PortPlanner.Griglia.Server {
	/** I pezzi della griglia sito per giorno, comuni alle Home e alla Pianificazione. Li disegna il componente pp-griglia.Una griglia pronta da disegnare per un certo numero di giorni. */
	interface periodoGrigliaViewModel {
		/** Primo e ultimo giorno, per esempio "17 nov – 23 nov". */
		periodo: string;
		colonne: PortPlanner.Griglia.Server.colonnaGrigliaViewModel[];
		righe: PortPlanner.Griglia.Server.rigaGrigliaViewModel[];
	}
	interface colonnaGrigliaViewModel {
		etichetta: string;
		oggi: boolean;
		/** Le due righe dell'intestazione quando le colonne sono strette. */
		numero: number;
		sigla: string;
		/** Sabato, domenica o festivo: la colonna ha lo sfondo dei giorni non feriali. */
		nonFeriale: boolean;
		/** Il nome della festa («Natale»), vuoto se non è un festivo. Compare nel tooltip e per i lettori di schermo. */
		nomeFestivo: string;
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
		/** La nota del marcatore rosso, per esempio "Capogruppo assente: Team 2". Vuota se non c'è niente da segnalare. */
		capogruppoAssente: string;
		/** Il testo letto da chi non vede la griglia. */
		descrizione: string;
	}
}
declare module server {
	interface grigliaViewModel {
	}
}
